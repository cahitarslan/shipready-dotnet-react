using App.Domain.Auditing;

namespace App.Domain.Transfers;

/// <summary>A completed move of money between two accounts of the same owner.</summary>
public sealed class Transfer : IAuditedEntity
{
    public const int IdempotencyKeyMaxLength = 64;

    private Transfer()
    {
        IdempotencyKey = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid OwnerId { get; private set; }

    public Guid FromAccountId { get; private set; }

    public Guid ToAccountId { get; private set; }

    public decimal Amount { get; private set; }

    /// <summary>Client-chosen key; the same key from the same owner is applied once.</summary>
    public string IdempotencyKey { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static Transfer Record(
        Guid ownerId,
        Guid fromAccountId,
        Guid toAccountId,
        decimal amount,
        string idempotencyKey,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey);
        return new Transfer
        {
            Id = Guid.CreateVersion7(now),
            OwnerId = ownerId,
            FromAccountId = fromAccountId,
            ToAccountId = toAccountId,
            Amount = amount,
            IdempotencyKey = idempotencyKey,
            CreatedAt = now.ToUniversalTime(),
        };
    }

    public bool HasSameRequest(Guid fromAccountId, Guid toAccountId, decimal amount) =>
        FromAccountId == fromAccountId && ToAccountId == toAccountId && Amount == amount;
}
