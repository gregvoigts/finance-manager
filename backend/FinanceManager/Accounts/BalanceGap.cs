using FinanceManager.Data;
using Microsoft.EntityFrameworkCore;

namespace FinanceManager.Accounts;

/// <summary>
/// Two consecutive reported balances that do not match the booked movements after <paramref name="From"/> up to and
/// including <paramref name="To"/>. A positive difference means that incoming money is missing.
/// </summary>
/// <param name="From">The date of the earlier reported balance.</param>
/// <param name="To">The date of the later reported balance.</param>
/// <param name="Difference">The change of the unexplained part between the two balances, in euros.</param>
public record BalanceGap(DateOnly From, DateOnly To, decimal Difference)
{
    /// <summary>Returns the gaps of each given account, oldest first.</summary>
    /// <param name="accounts">The accounts to check, with their reported balances and movements loaded.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The gaps by account id. An account without gaps has no entry.</returns>
    public static async Task<ILookup<int, BalanceGap>> FindAsync(
        IQueryable<Account> accounts, CancellationToken cancellationToken)
    {
        // Without a gap, the part of the balance that no movement explains is the same on every date.
        var balances = await accounts
            .SelectMany(account => account.ReportedBalances, (account, balance) => new
            {
                balance.AccountId,
                balance.Date,
                Unexplained = balance.Amount - account.MovementSides
                    .Where(side => !side.Pending && side.BookingDate <= balance.Date)
                    .Sum(side => side.Amount),
            })
            .OrderBy(balance => balance.AccountId).ThenBy(balance => balance.Date)
            .ToListAsync(cancellationToken);
        return balances.Zip(balances.Skip(1))
            .Where(pair => pair.First.AccountId == pair.Second.AccountId
                && pair.First.Unexplained != pair.Second.Unexplained)
            .ToLookup(
                pair => pair.First.AccountId,
                pair => new BalanceGap(
                    pair.First.Date, pair.Second.Date, pair.Second.Unexplained - pair.First.Unexplained));
    }
}
