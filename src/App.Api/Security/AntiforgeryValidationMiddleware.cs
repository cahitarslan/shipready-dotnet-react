using Microsoft.AspNetCore.Antiforgery;

namespace App.Api.Security;

/// <summary>
/// CSRF protection for the cookie-authenticated SPA: every state-changing request (anything but
/// GET, HEAD, OPTIONS, TRACE) must carry a valid antiforgery token in the X-XSRF-TOKEN header.
/// The SPA reads the token from GET /api/auth/antiforgery; the matching cookie is HttpOnly.
/// Runs after authorization, so anonymous calls to protected endpoints still get 401.
/// </summary>
public sealed class AntiforgeryValidationMiddleware(RequestDelegate next, IAntiforgery antiforgery, IProblemDetailsService problems)
{
    public const string HeaderName = "X-XSRF-TOKEN";

    public async Task InvokeAsync(HttpContext context)
    {
        var method = context.Request.Method;
        var safe = HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method) || HttpMethods.IsTrace(method);
        if (safe || context.GetEndpoint() is null || await antiforgery.IsRequestValidAsync(context))
        {
            await next(context);
            return;
        }

        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await problems.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails =
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Missing or invalid antiforgery token.",
                Detail = $"Get a token from GET /api/auth/antiforgery and send it in the {HeaderName} header.",
            },
        });
    }
}
