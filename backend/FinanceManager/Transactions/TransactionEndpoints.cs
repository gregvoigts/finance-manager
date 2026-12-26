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

    /// <summary>Returns the newest matching transactions, at most <paramref name="limit"/>, and the number of all matches.</summary>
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
            sides = sides.Where(side =>
                side.Counterparty.ToLower().Contains(text)
                || side.Purpose.ToLower().Contains(text)
                || side.CounterpartyIban.Contains(iban));
        }

        return new
        {
            Transactions = await sides
                .OrderByDescending(side => side.BookingDate).ThenBy(side => side.MovementId)
                .Take(Math.Max(limit, 0))
                .Select(side => new
                {
                    Id = side.MovementId,
                    AccountName = side.Account.Name,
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
