using App.Domain.Accounts;
using App.Domain.Auditing;
using App.Domain.Transfers;
using App.Infrastructure.Identity;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace App.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options), IDataProtectionKeyContext
{
    public DbSet<Account> Accounts => Set<Account>();

    public DbSet<Transfer> Transfers => Set<Transfer>();

    public DbSet<AuditEntry> AuditLog => Set<AuditEntry>();

    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Account>(e =>
        {
            e.ToTable("Accounts", t => t.HasCheckConstraint("CK_Accounts_Balance_NonNegative", "\"Balance\" >= 0"));
            e.HasKey(a => a.Id);
            e.Property(a => a.Name).HasMaxLength(Account.NameMaxLength).IsRequired();
            e.Property(a => a.Balance).HasPrecision(18, 2);
            e.HasIndex(a => a.OwnerId);
            e.HasOne<AppUser>().WithMany().HasForeignKey(a => a.OwnerId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Transfer>(e =>
        {
            e.ToTable("Transfers", t => t.HasCheckConstraint("CK_Transfers_Amount_Positive", "\"Amount\" > 0"));
            e.HasKey(t => t.Id);
            e.Property(t => t.Amount).HasPrecision(18, 2);
            e.Property(t => t.IdempotencyKey).HasMaxLength(Transfer.IdempotencyKeyMaxLength).IsRequired();
            e.HasIndex(t => new { t.OwnerId, t.IdempotencyKey }).IsUnique();
            e.HasOne<Account>().WithMany().HasForeignKey(t => t.FromAccountId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Account>().WithMany().HasForeignKey(t => t.ToAccountId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<AuditEntry>(e =>
        {
            e.ToTable("AuditLog");
            e.HasKey(a => a.Id);
            e.Property(a => a.Id).UseIdentityAlwaysColumn();
            e.Property(a => a.Action).HasMaxLength(AuditEntry.ActionMaxLength).IsRequired();
            e.Property(a => a.EntityType).HasMaxLength(AuditEntry.EntityTypeMaxLength).IsRequired();
            e.Property(a => a.EntityId).HasMaxLength(AuditEntry.EntityIdMaxLength).IsRequired();
            e.Property(a => a.CorrelationId).HasMaxLength(AuditEntry.CorrelationIdMaxLength).IsRequired();
            e.Property(a => a.Details).HasMaxLength(AuditEntry.DetailsMaxLength);
            e.HasIndex(a => a.ActorUserId);
            e.HasIndex(a => a.OccurredAt);
        });
    }
}
