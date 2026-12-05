using System.Security.Claims;
using App.Api.Security;
using App.Application.Abstractions;
using App.Application.Common;
using App.Infrastructure.Identity;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;

namespace App.Api.Endpoints;

public sealed record CredentialsRequest(string? Email, string? Password);

public sealed record AntiforgeryTokenResponse(string Token);

public sealed record MeResponse(Guid Id, string? Email, IReadOnlyList<string> Roles);

/// <summary>
/// Cookie sign-in for the same-origin SPA. The session cookie is HttpOnly, Secure and
/// SameSite=Strict; no token or key is ever returned to browser JavaScript.
/// </summary>
public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth").WithTags("Auth");
        group.MapGet("/antiforgery", GetAntiforgeryToken).AllowAnonymous();
        group.MapPost("/register", RegisterAsync).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.AuthPolicy);
        group.MapPost("/login", LoginAsync).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.AuthPolicy);
        group.MapPost("/logout", LogoutAsync);
        group.MapGet("/me", Me);
        return app;
    }

    /// <summary>
    /// Issues the antiforgery cookie (HttpOnly) and returns the matching request token, which the
    /// SPA sends back in the X-XSRF-TOKEN header. Fetch it again after login or logout, because
    /// the token is bound to the signed-in user.
    /// </summary>
    private static Ok<AntiforgeryTokenResponse> GetAntiforgeryToken(HttpContext context, IAntiforgery antiforgery)
    {
        var tokens = antiforgery.GetAndStoreTokens(context);
        return TypedResults.Ok(new AntiforgeryTokenResponse(tokens.RequestToken ?? string.Empty));
    }

    /// <summary>
    /// Creates the user and its "user.registered" audit row in one transaction. An e-mail that is
    /// already registered gets exactly the same 204 answer as a new one, so the endpoint cannot be
    /// used to find out who has an account; the SPA then signs in, which fails with the generic
    /// "Invalid email or password" unless the caller knows the existing password.
    /// </summary>
    private static async Task<Results<NoContent, ValidationProblem>> RegisterAsync(
        CredentialsRequest request,
        UserManager<AppUser> users,
        IUnitOfWork unitOfWork,
        IAuditTrail audit,
        HttpContext context)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["credentials"] = ["Email and password are required."] });
        }

        var email = request.Email.Trim();
        var user = new AppUser { Id = Guid.CreateVersion7(), UserName = email, Email = email };
        IdentityError[] errors = [];
        var outcome = await unitOfWork.ExecuteInTransactionAsync(
            async _ =>
            {
                var result = await users.CreateAsync(user, request.Password);
                if (!result.Succeeded)
                {
                    errors = [.. result.Errors];
                    return Result<Guid>.Fail(Failure.Validation("credentials", "rejected"));
                }

                audit.Record(new Actor(user.Id, context.GetCorrelationId()), "user.registered", "User", user.Id.ToString(), null);
                return Result<Guid>.Success(user.Id);
            },
            context.RequestAborted);

        // Identity validates the password before it looks for duplicates, so a weak password is
        // reported the same way whether or not the e-mail exists.
        var visible = errors.Where(e => e.Code is not ("DuplicateUserName" or "DuplicateEmail")).ToList();
        if (outcome.IsSuccess || visible.Count == 0)
        {
            return TypedResults.NoContent();
        }

        return TypedResults.ValidationProblem(new Dictionary<string, string[]>
        {
            ["credentials"] = [.. visible.Select(e => e.Description)],
        });
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> LoginAsync(
        CredentialsRequest request,
        SignInManager<AppUser> signIn,
        IUnitOfWork unitOfWork,
        IAuditTrail audit,
        HttpContext context)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password))
        {
            return InvalidCredentials();
        }

        var email = request.Email.Trim();
        var result = await signIn.PasswordSignInAsync(email, request.Password, isPersistent: false, lockoutOnFailure: true);

        // One generic answer for unknown user, wrong password and lockout: no account enumeration.
        // Failed attempts are not audit rows: an audit row needs an authenticated actor (SR-17).
        if (!result.Succeeded)
        {
            return InvalidCredentials();
        }

        var user = await signIn.UserManager.FindByNameAsync(email)
            ?? throw new InvalidOperationException("A user that just signed in was not found.");
        audit.Record(new Actor(user.Id, context.GetCorrelationId()), "user.signed_in", "User", user.Id.ToString(), null);
        await unitOfWork.SaveChangesAsync(context.RequestAborted);
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> LogoutAsync(SignInManager<AppUser> signIn)
    {
        await signIn.SignOutAsync();
        return TypedResults.NoContent();
    }

    private static Ok<MeResponse> Me(ClaimsPrincipal user) => TypedResults.Ok(new MeResponse(
        user.GetUserId(),
        user.FindFirstValue(ClaimTypes.Email) ?? user.FindFirstValue(ClaimTypes.Name),
        [.. user.FindAll(ClaimTypes.Role).Select(c => c.Value)]));

    private static ProblemHttpResult InvalidCredentials() =>
        TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Invalid email or password.");
}
