using App.Application.Abstractions;
using App.Domain.Accounts;
using App.Domain.Transfers;
using Microsoft.EntityFrameworkCore;

namespace App.Infrastructure.Persistence;

public sealed class AccountRepository(AppDbContext db) : IAccountRepository
{
    public async Task<IReadOnlyList<Account>> ListByOwnerAsync(Guid ownerId, CancellationToken cancellationToken) =>
        await db.Accounts.AsNoTracking().Where(a => a.OwnerId == ownerId).OrderBy(a => a.CreatedAt).ToListAsync(cancellationToken);

    public Task<Account?> FindOwnedAsync(Guid accountId, Guid ownerId, CancellationToken cancellationToken) =>
        db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == accountId && a.OwnerId == ownerId, cancellationToken);

    public async Task<IReadOnlyList<Account>> LockOwnedAsync(IReadOnlyCollection<Guid> accountIds, Guid ownerId, CancellationToken cancellationToken)
    {
        var ids = accountIds.Distinct().Order().ToArray();

        // FromSql turns the interpolated values into parameters; nothing is concatenated.
        return await db.Accounts
            .FromSql($"""SELECT * FROM "Accounts" WHERE "Id" = ANY({ids}) AND "OwnerId" = {ownerId} ORDER BY "Id" FOR UPDATE""")
            .AsTracking()
            .ToListAsync(cancellationToken);
    }

    public Task<Transfer?> FindTransferAsync(Guid ownerId, string idempotencyKey, CancellationToken cancellationToken) =>
        db.Transfers.AsNoTracking().FirstOrDefaultAsync(t => t.OwnerId == ownerId && t.IdempotencyKey == idempotencyKey, cancellationToken);

    public void Add(Account account) => db.Accounts.Add(account);

    public void Add(Transfer transfer) => db.Transfers.Add(transfer);
}
