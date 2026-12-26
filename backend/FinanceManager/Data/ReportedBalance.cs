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
}
