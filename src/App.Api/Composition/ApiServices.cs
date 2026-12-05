using App.Api.Endpoints;
using App.Api.Security;
using App.Application.Accounts;
using App.Infrastructure;
using App.Infrastructure.Identity;
using App.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;

namespace App.Api.Composition;

public static class ApiServices
{
    public static WebApplicationBuilder AddApiServices(this WebApplicationBuilder builder)
    {
        var services = builder.Services;
        var configuration = builder.Configuration;

        services.AddInfrastructure(configuration);
        services.AddScoped<AccountService>();

        services.AddProblemDetails();
        services.AddOpenApi();
        services.AddApiIdentity();
        services.AddApiRateLimiting(configuration);
        services.AddApiSecurityHeaders(builder.Environment);
        services.AddApiTransportSecurity(configuration);
        services.AddApiObservability(builder);

        services.AddHealthChecks().AddDbContextCheck<AppDbContext>("database", tags: ["ready"]);

        // Graceful shutdown (SR-24): on SIGTERM Kestrel stops accepting connections and in-flight
        // requests get this long to finish. Keep it below the orchestrator's grace period.
        var shutdownSeconds = configuration.GetValue("Shutdown:TimeoutSeconds", 30);
        services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(shutdownSeconds));
        return builder;
    }

    private static void AddApiIdentity(this IServiceCollection services)
    {
        services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
        services.AddIdentityCore<AppUser>(o =>
            {
                o.User.RequireUniqueEmail = true;

                // Length over composition rules (NIST SP 800-63B); Identity hashes with PBKDF2.
                o.Password.RequiredLength = 12;
                o.Password.RequireDigit = false;
                o.Password.RequireLowercase = false;
                o.Password.RequireUppercase = false;
                o.Password.RequireNonAlphanumeric = false;
                o.Lockout.MaxFailedAccessAttempts = 5;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager();

        services.ConfigureApplicationCookie(o =>
        {
            // __Host- prefix: browsers accept it only with Secure, Path=/ and no Domain.
            o.Cookie.Name = "__Host-app-session";
            o.Cookie.HttpOnly = true;
            o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            o.Cookie.SameSite = SameSiteMode.Strict;
            o.Cookie.Path = "/";
            o.ExpireTimeSpan = TimeSpan.FromHours(8);
            o.SlidingExpiration = true;

            // An API answers 401/403; it never redirects to a login page.
            o.Events.OnRedirectToLogin = context =>
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            };
            o.Events.OnRedirectToAccessDenied = context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            };
        });

        services.AddAntiforgery(o =>
        {
            o.HeaderName = AntiforgeryValidationMiddleware.HeaderName;
            o.Cookie.Name = "__Host-app-antiforgery";
            o.Cookie.HttpOnly = true;
            o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            o.Cookie.SameSite = SameSiteMode.Strict;
            o.Cookie.Path = "/";
        });

        // Deny by default: every endpoint needs a signed-in user unless it opts out with
        // AllowAnonymous (SR-04, SR-06).
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddPolicy(AdminEndpoints.AdminPolicy, p => p.RequireAuthenticatedUser().RequireRole(AdminEndpoints.AdminRole));

        // Cookie and antiforgery keys survive restarts and are shared by all instances.
        services.AddDataProtection().SetApplicationName("App").PersistKeysToDbContext<AppDbContext>();
    }

    private static void AddApiTransportSecurity(this IServiceCollection services, IConfiguration configuration)
    {
        // SR-13: one year, subdomains included. UseHsts runs outside Development only.
        services.AddHsts(o =>
        {
            o.MaxAge = TimeSpan.FromDays(365);
            o.IncludeSubDomains = true;
        });
        services.AddHttpsRedirection(o =>
        {
            o.RedirectStatusCode = StatusCodes.Status308PermanentRedirect;
            o.HttpsPort = configuration.GetValue<int?>("HttpsRedirection:HttpsPort");
        });
    }
}
