using App.Domain.Auditing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace App.Infrastructure.Persistence;

/// <summary>
/// Refuses to save a change to an <see cref="IAuditedEntity"/> unless an <see cref="AuditEntry"/>
/// is saved with it, so a new use case cannot forget its audit record (SR-17).
/// </summary>
public sealed class AuditGuardInterceptor : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Check(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Check(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private static void Check(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var entries = context.ChangeTracker.Entries().ToList();
        var auditedChange = entries.Any(e => e.Entity is IAuditedEntity && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted);
        var auditAdded = entries.Any(e => e.Entity is AuditEntry && e.State == EntityState.Added);
        if (auditedChange && !auditAdded)
        {
            throw new InvalidOperationException("A business change was about to be saved without an audit record.");
        }
    }
}
