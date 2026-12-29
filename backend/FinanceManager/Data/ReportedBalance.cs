using Microsoft.EntityFrameworkCore;

namespace FinanceManager.Data;

/// <summary>An account's balance at the end of a day. There is one per account and date.</summary>
[PrimaryKey(nameof(AccountId), nameof(Date))]
public class ReportedBalance
{
    /// <summary>The account whose balance is reported.</summary>
    public int AccountId { get; set; }
    /// <summary>The day for which the balance is reported, which is the end of that day.</summary>
    public DateOnly Date { get; set; }

    /// <summary>The balance in euros at the end of that day.</summary>
    [Precision(18, 2)]
    public decimal Amount { get; set; }

    /// <summary>
    /// A date in the future would stay the newest and hide later balances. The server runs in UTC, so the user's day
    /// may already be one ahead.
    /// </summary>
    /// <param name="date">The date to check.</param>
    /// <returns>Whether the date is later than tomorrow, in UTC.</returns>
    public static bool IsInFuture(DateOnly date) => date > DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1);
}
