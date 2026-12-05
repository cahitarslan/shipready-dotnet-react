using System.Diagnostics;
using System.Security.Claims;
using App.Application.Common;

namespace App.Api.Security;

public static class HttpContextExtensions
{
    /// <summary>The signed-in user's ID. Only call on endpoints that require authentication.</summary>
    public static Guid GetUserId(this ClaimsPrincipal user)
    {
        var value = user.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(value, out var id) ? id : throw new InvalidOperationException("The request has no authenticated user.");
    }

    /// <summary>The W3C trace ID when tracing is active, otherwise the ASP.NET Core request ID.</summary>
    public static string GetCorrelationId(this HttpContext context) =>
        Activity.Current?.TraceId.ToHexString() ?? context.TraceIdentifier;

    public static Actor ToActor(this HttpContext context) => new(context.User.GetUserId(), context.GetCorrelationId());
}
