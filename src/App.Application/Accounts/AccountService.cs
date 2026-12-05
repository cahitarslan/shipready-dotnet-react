using System.Globalization;
using App.Application.Abstractions;
using App.Application.Common;
using App.Domain.Accounts;
using App.Domain.Transfers;

namespace App.Application.Accounts;

public sealed record AccountDto(Guid Id, string Name, decimal Balance, DateTimeOffset CreatedAt);

public sealed record OpenAccountCommand(string? Name, decimal InitialDeposit);

public sealed record TransferCommand(Guid FromAccountId, Guid ToAccountId, decimal Amount, string? IdempotencyKey);

public sealed record TransferDto(Guid Id, Guid FromAccountId, Guid ToAccountId, decimal Amount, DateTimeOffset CreatedAt);

/// <param name="Transfer">The transfer that was applied.</param>
/// <param name="Replayed">True when the idempotency key was seen before and nothing new was applied.</param>
public sealed record TransferOutcome(TransferDto Transfer, bool Replayed);

public sealed class AccountService(
    IAccountRepository accounts,
    IUnitOfWork unitOfWork,
    IAuditTrail audit,
    TimeProvider clock)
{
    public const string AccountOpenedAction = "account.opened";
    public const string TransferExecutedAction = "transfer.executed";

    public async Task<IReadOnlyList<AccountDto>> ListAsync(Actor actor, CancellationToken cancellationToken)
    {
        var owned = await accounts.ListByOwnerAsync(actor.UserId, cancellationToken);
        return [.. owned.Select(ToDto)];
    }

    /// <summary>Object-level authorization: another user's account is reported as not found.</summary>
    public async Task<Result<AccountDto>> GetAsync(Actor actor, Guid accountId, CancellationToken cancellationToken)
    {
        var account = await accounts.FindOwnedAsync(accountId, actor.UserId, cancellationToken);
        return account is null ? Result<AccountDto>.Fail(Failure.NotFound()) : Result<AccountDto>.Success(ToDto(account));
    }

    public async Task<Result<AccountDto>> OpenAsync(Actor actor, OpenAccountCommand command, CancellationToken cancellationToken)
    {
        var name = command.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > Account.NameMaxLength)
        {
            return Result<AccountDto>.Fail(Failure.Validation("name", $"Name is required and at most {Account.NameMaxLength} characters."));
        }

        if (!MoneyRules.IsValidAmount(command.InitialDeposit, allowZero: true))
        {
            return Result<AccountDto>.Fail(Failure.Validation("initialDeposit", AmountRuleText(allowZero: true)));
        }

        var account = Account.Open(actor.UserId, name, command.InitialDeposit, clock.GetUtcNow());
        accounts.Add(account);
        audit.Record(actor, AccountOpenedAction, nameof(Account), account.Id.ToString(), Invariant($"initialDeposit={account.Balance}"));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result<AccountDto>.Success(ToDto(account));
    }

    /// <summary>
    /// Moves money between two accounts of the caller in one transaction, under row locks, applied
    /// once per idempotency key (SR-10, SR-11).
    /// </summary>
    public async Task<Result<TransferOutcome>> TransferAsync(Actor actor, TransferCommand command, CancellationToken cancellationToken)
    {
        var validation = Validate(command);
        if (validation is not null)
        {
            return Result<TransferOutcome>.Fail(validation);
        }

        var key = command.IdempotencyKey!;
        return await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var locked = await accounts.LockOwnedAsync([command.FromAccountId, command.ToAccountId], actor.UserId, ct);

                // Checked after taking the locks: a concurrent request with the same key has
                // either committed (and is found here) or is still waiting behind us.
                var previous = await accounts.FindTransferAsync(actor.UserId, key, ct);
                if (previous is not null)
                {
                    return previous.HasSameRequest(command.FromAccountId, command.ToAccountId, command.Amount)
                        ? Result<TransferOutcome>.Success(new TransferOutcome(ToDto(previous), Replayed: true))
                        : Result<TransferOutcome>.Fail(Failure.Conflict("The idempotency key was already used for a different transfer."));
                }

                var from = locked.FirstOrDefault(a => a.Id == command.FromAccountId);
                var to = locked.FirstOrDefault(a => a.Id == command.ToAccountId);
                if (from is null || to is null)
                {
                    return Result<TransferOutcome>.Fail(Failure.NotFound());
                }

                if (!from.CanDebit(command.Amount))
                {
                    return Result<TransferOutcome>.Fail(Failure.Conflict("Insufficient funds."));
                }

                from.Debit(command.Amount);
                to.Credit(command.Amount);
                var transfer = Transfer.Record(actor.UserId, from.Id, to.Id, command.Amount, key, clock.GetUtcNow());
                accounts.Add(transfer);
                audit.Record(
                    actor,
                    TransferExecutedAction,
                    nameof(Transfer),
                    transfer.Id.ToString(),
                    Invariant($"from={from.Id};to={to.Id};amount={command.Amount}"));
                return Result<TransferOutcome>.Success(new TransferOutcome(ToDto(transfer), Replayed: false));
            },
            cancellationToken);
    }

    private static Failure? Validate(TransferCommand command)
    {
        if (string.IsNullOrWhiteSpace(command.IdempotencyKey)
            || command.IdempotencyKey.Length > Transfer.IdempotencyKeyMaxLength
            || !command.IdempotencyKey.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
        {
            return Failure.Validation("Idempotency-Key", $"Send an Idempotency-Key header of 1 to {Transfer.IdempotencyKeyMaxLength} letters, digits, '-' or '_'.");
        }

        if (command.FromAccountId == Guid.Empty || command.ToAccountId == Guid.Empty)
        {
            return Failure.Validation("accountId", "Both account IDs are required.");
        }

        if (command.FromAccountId == command.ToAccountId)
        {
            return Failure.Validation("toAccountId", "Source and destination accounts must differ.");
        }

        return MoneyRules.IsValidAmount(command.Amount, allowZero: false) ? null : Failure.Validation("amount", AmountRuleText(allowZero: false));
    }

    private static string AmountRuleText(bool allowZero) => Invariant(
        $"Amount must be {(allowZero ? "zero or more" : "greater than zero")}, at most {MoneyRules.MaxAmount} and have at most {MoneyRules.MaxDecimals} decimals.");

    private static string Invariant(FormattableString value) => value.ToString(CultureInfo.InvariantCulture);

    private static AccountDto ToDto(Account a) => new(a.Id, a.Name, a.Balance, a.CreatedAt);

    private static TransferDto ToDto(Transfer t) => new(t.Id, t.FromAccountId, t.ToAccountId, t.Amount, t.CreatedAt);
}
