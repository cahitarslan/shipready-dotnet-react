using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace App.Api.Security;

public static class RateLimitPolicies
{
    /// <summary>Endpoint policy for login and register.</summary>
    public const string AuthPolicy = "auth";

    public static IServiceCollection AddApiRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<RateLimitOptions>()
            .Bind(configuration.GetSection(RateLimitOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = OnRejectedAsync;

            // Signed-in callers are limited per user ID, so one user cannot spread load over many
            // IPs and many users behind one NAT do not share a budget. Anonymous calls fall back
            // to the client IP because there is nothing else to key on.
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            {
                var limits = Limits(context);
                var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
                return userId is not null
                    ? RateLimitPartition.GetFixedWindowLimiter("user:" + userId, _ => Window(limits.PerUserPermitLimit, limits))
                    : RateLimitPartition.GetFixedWindowLimiter("ip:" + ClientIp(context), _ => Window(limits.AnonymousPermitLimit, limits));
            });

            options.AddPolicy(AuthPolicy, context =>
            {
                var limits = Limits(context);
                return RateLimitPartition.GetFixedWindowLimiter("auth:" + ClientIp(context), _ => Window(limits.AuthPermitLimit, limits));
            });
        });
        return services;
    }

    private static RateLimitOptions Limits(HttpContext context) =>
        context.RequestServices.GetRequiredService<IOptions<RateLimitOptions>>().Value;

    private static FixedWindowRateLimiterOptions Window(int permits, RateLimitOptions limits) => new()
    {
        PermitLimit = permits,
        Window = TimeSpan.FromSeconds(limits.WindowSeconds),
        QueueLimit = 0,
        AutoReplenishment = true,
    };

    private static string ClientIp(HttpContext context) => context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private static async ValueTask OnRejectedAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        var http = context.HttpContext;
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            http.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        }

        var problems = http.RequestServices.GetRequiredService<IProblemDetailsService>();
        await problems.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            ProblemDetails = { Status = StatusCodes.Status429TooManyRequests, Title = "Too many requests. Retry later." },
        });
    }
}
