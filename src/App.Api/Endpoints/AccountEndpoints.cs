using App.Api.Security;
using App.Application.Accounts;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace App.Api.Endpoints;

public sealed record OpenAccountRequest(string? Name, decimal InitialDeposit);

public sealed record TransferRequest(Guid FromAccountId, Guid ToAccountId, decimal Amount);

/// <summary>
/// Account endpoints. They carry no explicit authorization metadata: the fallback policy requires
/// an authenticated user, and AccountService enforces ownership on every lookup by ID.
/// </summary>
public static class AccountEndpoints
{
    public static IEndpointRouteBuilder MapAccountEndpoints(this IEndpointRouteBuilder app)
    {
        var accounts = app.MapGroup("/api/accounts").WithTags("Accounts");
        accounts.MapGet("/", ListAsync);
        accounts.MapGet("/{id:guid}", GetAsync).WithName("GetAccount");
        accounts.MapPost("/", OpenAsync);

        app.MapPost("/api/transfers", TransferAsync).WithTags("Transfers");
        return app;
    }

    private static async Task<Ok<IReadOnlyList<AccountDto>>> ListAsync(HttpContext context, AccountService service, CancellationToken ct) =>
        TypedResults.Ok(await service.ListAsync(context.ToActor(), ct));

    private static async Task<IResult> GetAsync(Guid id, HttpContext context, AccountService service, CancellationToken ct)
    {
        var result = await service.GetAsync(context.ToActor(), id, ct);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error!.ToProblem();
    }

    private static async Task<IResult> OpenAsync(OpenAccountRequest request, HttpContext context, AccountService service, CancellationToken ct)
    {
        var result = await service.OpenAsync(context.ToActor(), new OpenAccountCommand(request.Name, request.InitialDeposit), ct);
        return result.IsSuccess
            ? TypedResults.CreatedAtRoute(result.Value, "GetAccount", new { id = result.Value!.Id })
            : result.Error!.ToProblem();
    }

    private static async Task<IResult> TransferAsync(
        TransferRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        HttpContext context,
        AccountService service,
        CancellationToken ct)
    {
        var command = new TransferCommand(request.FromAccountId, request.ToAccountId, request.Amount, idempotencyKey);
        var result = await service.TransferAsync(context.ToActor(), command, ct);
        if (!result.IsSuccess)
        {
            return result.Error!.ToProblem();
        }

        var outcome = result.Value!;
        return outcome.Replayed
            ? TypedResults.Ok(outcome.Transfer)
            : TypedResults.Created((string?)null, outcome.Transfer);
    }
}
