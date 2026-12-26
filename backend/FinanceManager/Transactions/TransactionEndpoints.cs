using System.Security.Claims;
using FinanceManager.Auth;
using FinanceManager.Data;
using Microsoft.EntityFrameworkCore;

namespace FinanceManager.Transactions;

public static class TransactionEndpoints
{
    private record Assignment(int? CategoryId);

    public static void MapTransactions(this IEndpointRouteBuilder api)
    {
        api.MapGet("/transactions", ListAsync);
        api.MapPut("/transactions/{id:int}/category", CategorizeAsync);
    }

    /// <summary>
    /// Returns the newest matching transactions and transfers, at most <paramref name="limit"/>, and the number of all
    /// matches. A transfer is seen from the filtered account, otherwise from the sender if that side matches.
    /// A parent category includes its subcategories. Transfers have no category but do not count as uncategorized.
    /// Whether an AI categorization is uncertain depends on the current threshold.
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
        int? categoryId = null,
        bool uncategorized = false,
        bool ai = false,
        bool uncertain = false,
        int limit = 200)
    {
        var userId = user.GetId();
        var threshold = await db.AiSettings
            .Where(settings => settings.UserId == userId)
            .Select(settings => (int?)settings.ConfidenceThreshold)
            .SingleOrDefaultAsync(cancellationToken) ?? AiSettings.DefaultConfidenceThreshold;
        var sides = db.MovementSides.Where(side =>
            side.Account.UserId == userId
            && (accountId == null || side.AccountId == accountId)
            && (from == null || side.BookingDate >= from)
            && (to == null || side.BookingDate <= to)
            && (!pending || side.Pending)
            && (categoryId == null
                || side.Movement.CategoryId == categoryId || side.Movement.Category!.ParentId == categoryId)
            && (!uncategorized || (side.Movement.CategoryId == null && side.Movement.Sides.Count == 1))
            && (!ai || side.Movement.CategorizedBy == Categorizer.Ai)
            && (!uncertain || side.Movement.Confidence < threshold));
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
                    side.Movement.CategoryId,
                    side.Movement.CategorizedBy,
                    side.Movement.Confidence,
                    Uncertain = side.Movement.Confidence != null && side.Movement.Confidence < threshold,
                })
                .ToListAsync(cancellationToken),
            Total = await sides.CountAsync(cancellationToken),
        };
    }

    /// <summary>Records the user's choice; null removes the category.</summary>
    private static async Task<IResult> CategorizeAsync(
        int id, Assignment input, ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        var userId = user.GetId();
        // Otherwise the transaction could become a transfer, or the category disappear, between check and update.
        await using var transaction = await db.BeginExclusiveAsync(userId, cancellationToken);
        var movement = await db.Movements
            .Include(m => m.Sides)
            .SingleOrDefaultAsync(m => m.Id == id && m.Sides.Any(side => side.Account.UserId == userId), cancellationToken);
        if (movement is null)
        {
            return Results.Problem("Diesen Umsatz gibt es nicht mehr.", statusCode: 404);
        }

        if (movement.Sides.Count > 1)
        {
            return Results.Problem("Eine Umbuchung kann keine Kategorie haben.", statusCode: 409);
        }

        if (input.CategoryId is null)
        {
            movement.RemoveCategory();
        }
        else if (await db.Categories.AnyAsync(c => c.Id == input.CategoryId && c.UserId == userId, cancellationToken))
        {
            movement.CategoryId = input.CategoryId;
            movement.CategorizedBy = Categorizer.User;
            movement.Confidence = null;
        }
        else
        {
            return Results.Problem("Diese Kategorie gibt es nicht.", statusCode: 400);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Results.NoContent();
    }
}
