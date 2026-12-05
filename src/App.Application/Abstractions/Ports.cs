using App.Application.Common;
using App.Domain.Accounts;
using App.Domain.Transfers;

namespace App.Application.Abstractions;

public interface IAccountRepository
{
    Task<IReadOnlyList<Account>> ListByOwnerAsync(Guid ownerId, CancellationToken cancellationToken);

    /// <summary>Returns the account only when <paramref name="ownerId"/> owns it.</summary>
    Task<Account?> FindOwnedAsync(Guid accountId, Guid ownerId, CancellationToken cancellationToken);

    /// <summary>
    /// Loads the owner's accounts with the given IDs and holds a row lock on each until the
    /// current transaction ends. Rows are locked in ID order so two transfers cannot deadlock.
    /// </summary>
    Task<IReadOnlyList<Account>> LockOwnedAsync(IReadOnlyCollection<Guid> accountIds, Guid ownerId, CancellationToken cancellationToken);

    Task<Transfer?> FindTransferAsync(Guid ownerId, string idempotencyKey, CancellationToken cancellationToken);

    void Add(Account account);

    void Add(Transfer transfer);
}

public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Runs <paramref name="work"/> in one database transaction. Changes are saved and committed
    /// only when it returns success; on failure or exception nothing is written.
    /// </summary>
    Task<Result<T>> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<Result<T>>> work, CancellationToken cancellationToken);
}

public sealed record AuditRecordDto(
    long Id,
    DateTimeOffset OccurredAt,
    Guid ActorUserId,
    string Action,
    string EntityType,
    string EntityId,
    string CorrelationId);

public interface IAuditTrail
{
    /// <summary>Adds an audit record to the current unit of work; it is saved with the change.</summary>
    void Record(Actor actor, string action, string entityType, string entityId, string? details);

    Task<IReadOnlyList<AuditRecordDto>> ListRecentAsync(int take, CancellationToken cancellationToken);
}
