namespace App.Domain.Auditing;

/// <summary>
/// One append-only audit record: who did what to which entity, when (UTC), and under which
/// correlation ID. Rows are never updated or deleted (the runtime database role has no UPDATE or
/// DELETE grant on the table, and a trigger rejects both for every role).
/// </summary>
public sealed class AuditEntry
{
    public const int ActionMaxLength = 100;
    public const int EntityTypeMaxLength = 100;
    public const int EntityIdMaxLength = 100;
    public const int CorrelationIdMaxLength = 100;
    public const int DetailsMaxLength = 2000;

    private AuditEntry()
    {
        Action = string.Empty;
        EntityType = string.Empty;
        EntityId = string.Empty;
        CorrelationId = string.Empty;
    }

    public long Id { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public Guid ActorUserId { get; private set; }

    public string Action { get; private set; }

    public string EntityType { get; private set; }

    public string EntityId { get; private set; }

    public string CorrelationId { get; private set; }

    public string? Details { get; private set; }

    public static AuditEntry Create(
        Guid actorUserId,
        string action,
        string entityType,
        string entityId,
        string correlationId,
        DateTimeOffset occurredAt,
        string? details)
    {
        if (actorUserId == Guid.Empty)
        {
            throw new ArgumentException("An audit record needs the acting user.", nameof(actorUserId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        ArgumentException.ThrowIfNullOrWhiteSpace(entityType);
        ArgumentException.ThrowIfNullOrWhiteSpace(entityId);
        ArgumentException.ThrowIfNullOrWhiteSpace(correlationId);

        return new AuditEntry
        {
            ActorUserId = actorUserId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            CorrelationId = Truncate(correlationId, CorrelationIdMaxLength),
            OccurredAt = occurredAt.ToUniversalTime(),
            Details = details is null ? null : Truncate(details, DetailsMaxLength),
        };
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}
