namespace App.Domain.Auditing;

/// <summary>
/// Marks an entity whose changes are business operations. Saving a change to one without an
/// <see cref="AuditEntry"/> in the same unit of work is refused by the persistence layer.
/// </summary>
#pragma warning disable CA1040 // Marker interface on purpose: the persistence guard looks for it.
public interface IAuditedEntity;
#pragma warning restore CA1040
