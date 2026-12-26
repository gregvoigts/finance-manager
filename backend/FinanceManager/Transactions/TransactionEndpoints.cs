using System.Security.Claims;
using FinanceManager.Auth;
using FinanceManager.Data;
using Microsoft.EntityFrameworkCore;

namespace FinanceManager.Transactions;

public static class TransactionEndpoints
{
    public static void MapTransactions(this IEndpointRouteBuilder api)
    {
        api.MapGet("/transactions", ListAsync);
    }

    /// <summary>
    /// Returns the newest matching transactions and transfers, at most <paramref name="limit"/>, and the number of all
    /// matches. A transfer is seen from the filtered account, otherwise from the sender if that side matches.
    /// </summary>
    private static async Task<object> ListAsync(
        ClaimsPrincipal user,
        AppDbContext db,
        CancellationToken cancellationToken,
        string? search = null,
        int? accountId = null,
        DateOnly? from = null,
        DateOnly? to = null,
        bool pending = false,
        int limit = 200)
    {
        var userId = user.GetId();
        var sides = db.MovementSides.Where(side =>
            side.Account.UserId == userId
            && (accountId == null || side.AccountId == accountId)
            && (from == null || side.BookingDate >= from)
            && (to == null || side.BookingDate <= to)
            && (!pending || side.Pending));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var text = search.Trim().ToLowerInvariant();
            var iban = Account.NormalizeIban(search);
            // The list shows a transfer's other account as the counterparty, so its name is searched too.
            sides = sides.Where(side => side.Movement.Sides.Any(either =>
                either.Counterparty.ToLower().Contains(text)
                || either.Purpose.ToLower().Contains(text)
                || either.CounterpartyIban.Contains(iban)
                || (side.Movement.Sides.Count > 1 && either.Account.Name.ToLower().Contains(text))));
        }

        // Lists a transfer once. The account decides only if the amount is zero.
        var matching = sides;
        sides = matching.Where(side => !matching.Any(other =>
            other.MovementId == side.MovementId
            && (other.Amount < side.Amount || (other.Amount == side.Amount && other.AccountId < side.AccountId))));

        return new
        {
            Transactions = await sides
                .OrderByDescending(side => side.BookingDate).ThenBy(side => side.MovementId)
                .Take(Math.Max(limit, 0))
                .Select(side => new
                {
                    Id = side.MovementId,
                    AccountName = side.Account.Name,
                    // Null for a transaction.
                    TransferAccountName = side.Movement.Sides
                        .Where(other => other.AccountId != side.AccountId)
                        .Select(other => other.Account.Name)
                        .FirstOrDefault(),
                    side.BookingDate,
                    side.ValueDate,
                    side.Counterparty,
                    side.CounterpartyIban,
                    side.Purpose,
                    side.Amount,
                    side.Pending,
                })
                .ToListAsync(cancellationToken),
            Total = await sides.CountAsync(cancellationToken),
        };
    }
}
