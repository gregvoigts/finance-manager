using Microsoft.EntityFrameworkCore;

namespace FinanceManager.Data;

/// <summary>An account's balance at the end of a day. There is one per account and date.</summary>
[PrimaryKey(nameof(AccountId), nameof(Date))]
public class ReportedBalance
{
    public int AccountId { get; set; }
    public DateOnly Date { get; set; }

    [Precision(18, 2)]
    public decimal Amount { get; set; }

    /// <summary>
    /// A date in the future would stay the newest and hide later balances. The server runs in UTC, so the user's day
    /// may already be one ahead.
    /// </summary>
    public static bool IsInFuture(DateOnly date) => date > DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1);
}
