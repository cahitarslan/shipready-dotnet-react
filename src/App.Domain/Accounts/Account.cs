using App.Domain.Auditing;

namespace App.Domain.Accounts;

/// <summary>An account with a balance, owned by exactly one user.</summary>
public sealed class Account : IAuditedEntity
{
    public const int NameMaxLength = 100;

    private Account()
    {
        Name = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid OwnerId { get; private set; }

    public string Name { get; private set; }

    public decimal Balance { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static Account Open(Guid ownerId, string name, decimal openingBalance, DateTimeOffset now)
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("An account needs an owner.", nameof(ownerId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!MoneyRules.IsValidAmount(openingBalance, allowZero: true))
        {
            throw new ArgumentOutOfRangeException(nameof(openingBalance));
        }

        return new Account
        {
            Id = Guid.CreateVersion7(now),
            OwnerId = ownerId,
            Name = name.Trim(),
            Balance = openingBalance,
            CreatedAt = now.ToUniversalTime(),
        };
    }

    public bool IsOwnedBy(Guid userId) => OwnerId == userId;

    public bool CanDebit(decimal amount) => MoneyRules.IsValidAmount(amount, allowZero: false) && Balance >= amount;

    public void Debit(decimal amount)
    {
        if (!CanDebit(amount))
        {
            throw new InvalidOperationException("Insufficient funds or invalid amount.");
        }

        Balance -= amount;
    }

    public void Credit(decimal amount)
    {
        if (!MoneyRules.IsValidAmount(amount, allowZero: false))
        {
            throw new ArgumentOutOfRangeException(nameof(amount));
        }

        Balance += amount;
    }
}
