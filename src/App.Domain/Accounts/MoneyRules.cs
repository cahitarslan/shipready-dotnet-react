namespace App.Domain.Accounts;

/// <summary>Business limits for money amounts (SR-08).</summary>
public static class MoneyRules
{
    /// <summary>Largest amount a single operation may move.</summary>
    public const decimal MaxAmount = 1_000_000m;

    /// <summary>Amounts carry at most two decimal places.</summary>
    public const int MaxDecimals = 2;

    public static bool IsValidAmount(decimal amount, bool allowZero)
    {
        if (amount < 0m || (!allowZero && amount == 0m) || amount > MaxAmount)
        {
            return false;
        }

        return decimal.Round(amount, MaxDecimals) == amount;
    }
}
