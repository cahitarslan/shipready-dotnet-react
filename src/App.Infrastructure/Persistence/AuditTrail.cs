using App.Application.Abstractions;
using App.Application.Common;
using App.Domain.Auditing;
using Microsoft.EntityFrameworkCore;

namespace App.Infrastructure.Persistence;

/// <summary>
/// Adds audit rows to the same DbContext as the business change, so both are written by one
/// SaveChanges in one transaction: there is never a change without its audit row, or the reverse.
/// </summary>
public sealed class AuditTrail(AppDbContext db, TimeProvider clock) : IAuditTrail
{
    public void Record(Actor actor, string action, string entityType, string entityId, string? details) =>
        db.AuditLog.Add(AuditEntry.Create(actor.UserId, action, entityType, entityId, actor.CorrelationId, clock.GetUtcNow(), details));

    public async Task<IReadOnlyList<AuditRecordDto>> ListRecentAsync(int take, CancellationToken cancellationToken) =>
        await db.AuditLog.AsNoTracking()
            .OrderByDescending(a => a.Id)
            .Take(Math.Clamp(take, 1, 200))
            .Select(a => new AuditRecordDto(a.Id, a.OccurredAt, a.ActorUserId, a.Action, a.EntityType, a.EntityId, a.CorrelationId))
            .ToListAsync(cancellationToken);
}
