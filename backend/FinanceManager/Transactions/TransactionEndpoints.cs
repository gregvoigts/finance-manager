using System.Linq.Expressions;
using System.Security.Claims;
using FinanceManager.Auth;
using FinanceManager.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace FinanceManager.Transactions;

/// <summary>The endpoints for the transactions and transfers of a user.</summary>
public static class TransactionEndpoints
{
    /// <summary>What the user enters to categorize a transaction.</summary>
    /// <param name="CategoryId">The id of the category, or null to remove the category.</param>
    private record Assignment(int? CategoryId);

    /// <summary>What the user selects to merge.</summary>
    /// <param name="Ids">The ids of the two entries, in any order.</param>
    private record Selection(int[]? Ids);

    /// <summary>Adds the endpoints that list, show, categorize and merge transactions.</summary>
    /// <param name="api">The group of all endpoints that need a login.</param>
    public static void MapTransactions(this IEndpointRouteBuilder api)
    {
        api.MapGet("/transactions", ListAsync);
        api.MapGet("/transactions/{id:int}", GetAsync);
        api.MapPut("/transactions/{id:int}/category", CategorizeAsync);
        api.MapPost("/transactions/merge", MergeAsync);
    }

    /// <summary>
    /// Returns the first matching transactions and transfers, the newest unless sorted otherwise, at most
    /// <paramref name="limit"/>, and the number of all matches. A transfer is listed once, seen from the sender if that
    /// side matches, otherwise from the recipient. Its amount is to be shown with a sign only if AmountHasSign, which
    /// means that exactly one of its accounts is selected. Transfers have no category but do not count as
    /// uncategorized. Whether an AI categorization is uncertain depends on the current threshold. Income and expenses
    /// are the same as in the monthly report.
    /// </summary>
    /// <param name="user">The logged-in user, who sees only their own entries.</param>
    /// <param name="db">The database.</param>
    /// <param name="accountId">The accounts whose entries are listed. Empty for all accounts.</param>
    /// <param name="cancellationToken">Cancels the queries.</param>
    /// <param name="search">
    /// A part of a counterparty, purpose, IBAN or, for a transfer, of an account name or the word "Umbuchung".
    /// </param>
    /// <param name="from">The first booking date, or null for no limit.</param>
    /// <param name="to">The last booking date, or null for no limit.</param>
    /// <param name="pending">Whether to list only pending entries.</param>
    /// <param name="categoryId">The category, with its subcategories, or null for all entries.</param>
    /// <param name="withoutSubcategories">
    /// Whether <paramref name="categoryId"/> leaves out its subcategories. No effect without a category.
    /// </param>
    /// <param name="uncategorized">Whether to list only transactions without a category.</param>
    /// <param name="ai">Whether to list only transactions categorized by the AI.</param>
    /// <param name="uncertain">Whether to list only transactions whose AI categorization is uncertain.</param>
    /// <param name="type">"income", "expense", "transfer" or null for all entries.</param>
    /// <param name="sort">The column to sort by: "date", "counterparty", "account", "category" or "amount".</param>
    /// <param name="ascending">Whether the smallest value comes first instead of the largest.</param>
    /// <param name="limit">The highest number of entries to return.</param>
    /// <returns>
    /// The entries as Transactions and the number of all matches as Total, or a problem if the type or column is
    /// unknown.
    /// </returns>
    private static async Task<IResult> ListAsync(
        ClaimsPrincipal user,
        AppDbContext db,
        int[] accountId,
        CancellationToken cancellationToken,
        string? search = null,
        DateOnly? from = null,
        DateOnly? to = null,
        bool pending = false,
        int? categoryId = null,
        bool withoutSubcategories = false,
        bool uncategorized = false,
        bool ai = false,
        bool uncertain = false,
        string? type = null,
        string sort = "date",
        bool ascending = false,
        int limit = 200)
    {
        if (type is not (null or "income" or "expense" or "transfer"))
        {
            return Results.Problem("Diesen Typ gibt es nicht.", statusCode: 400);
        }

        if (sort is not ("date" or "counterparty" or "account" or "category" or "amount"))
        {
            return Results.Problem("Nach dieser Spalte lässt sich nicht sortieren.", statusCode: 400);
        }

        int userId = user.GetId();
        int threshold = await GetThresholdAsync(userId, db, cancellationToken);
        IQueryable<MovementSide> sides = db.MovementSides.Where(side =>
            side.Account.UserId == userId
            && (accountId.Length == 0 || accountId.Contains(side.AccountId))
            && (from == null || side.BookingDate >= from)
            && (to == null || side.BookingDate <= to)
            && (!pending || side.Pending)
            && (categoryId == null
                || side.Movement.CategoryId == categoryId
                || (!withoutSubcategories && side.Movement.Category!.ParentId == categoryId))
            && (!uncategorized || (side.Movement.CategoryId == null && side.Movement.Sides.Count == 1))
            && (!ai || side.Movement.CategorizedBy == Categorizer.Ai)
            && (!uncertain || side.Movement.Confidence < threshold));
        if (!string.IsNullOrWhiteSpace(search))
        {
            string text = search.Trim().ToLowerInvariant();
            string iban = Account.NormalizeIban(search);
            // The list names a transfer "Umbuchung" and shows both accounts, so these are searched too.
            bool namesTransfers = "umbuchung".Contains(text);
            sides = sides.Where(side => side.Movement.Sides.Any(either =>
                either.Counterparty.ToLower().Contains(text)
                || either.Purpose.ToLower().Contains(text)
                || either.CounterpartyIban!.Contains(iban)
                || (side.Movement.Sides.Count > 1
                    && (namesTransfers || either.Account.Name.ToLower().Contains(text)))));
        }

        if (type == "transfer")
        {
            sides = sides.Where(side => side.Movement.Sides.Count > 1);
        }
        else if (type is not null)
        {
            IQueryable<int> categorizedIncome = SelectCategorizedIncome(db.MovementSides.Where(side =>
                side.Account.UserId == userId && (accountId.Length == 0 || accountId.Contains(side.AccountId))));
            sides = sides.Where(side =>
                side.Movement.Sides.Count == 1
                && (side.Movement.CategoryId == null ? side.Amount > 0 : categorizedIncome.Contains(side.MovementId))
                    == (type == "income"));
        }

        // Lists a transfer once. The account decides only if the amount is zero.
        IQueryable<MovementSide> matching = sides;
        sides = matching.Where(side => !matching.Any(other =>
            other.MovementId == side.MovementId
            && (other.Amount < side.Amount || (other.Amount == side.Amount && other.AccountId < side.AccountId))));

        return Results.Ok(new
        {
            Transactions = await Sort(sides, sort, ascending, accountId)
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
                    // Null for a transaction, like the recipient. The order is the one that decides which side is
                    // listed.
                    SenderName = side.Movement.Sides.Count == 1 ? null : side.Movement.Sides
                        .OrderBy(either => either.Amount).ThenBy(either => either.AccountId)
                        .Select(either => either.Account.Name)
                        .First(),
                    RecipientName = side.Movement.Sides.Count == 1 ? null : side.Movement.Sides
                        .OrderByDescending(either => either.Amount).ThenByDescending(either => either.AccountId)
                        .Select(either => either.Account.Name)
                        .First(),
                    HalfKnown = side.Movement.Sides.Count > 1
                        && side.Movement.Sides.Any(either => either.Original == null),
                    side.BookingDate,
                    side.ValueDate,
                    side.Counterparty,
                    CounterpartyIban = side.CounterpartyIban ?? "",
                    side.Purpose,
                    side.Amount,
                    // A transfer has a direction only as seen from one of its accounts.
                    AmountHasSign = side.Movement.Sides.Count == 1
                        || side.Movement.Sides.Count(either => accountId.Contains(either.AccountId)) == 1,
                    // A transfer is final only when both sides are.
                    Pending = side.Movement.Sides.Any(either => either.Pending),
                    side.Movement.CategoryId,
                    side.Movement.CategorizedBy,
                    side.Movement.Confidence,
                    Uncertain = side.Movement.Confidence != null && side.Movement.Confidence < threshold,
                })
                .ToListAsync(cancellationToken),
            Total = await sides.CountAsync(cancellationToken),
        });
    }

    /// <summary>
    /// Sorts the list by what its rows show. Entries without a category come last in both directions when sorting by
    /// category. Equal entries are sorted by newest booking date and then by number, so that the order is always the
    /// same.
    /// </summary>
    /// <param name="sides">The side of each entry from which it is listed.</param>
    /// <param name="sort">The column as in the address. Any unknown one sorts by date.</param>
    /// <param name="ascending">Whether the smallest value comes first instead of the largest.</param>
    /// <param name="accountId">The selected accounts, which decide whether a transfer's amount has a sign.</param>
    /// <returns>The sorted sides.</returns>
    private static IQueryable<MovementSide> Sort(
        IQueryable<MovementSide> sides, string sort, bool ascending, int[] accountId)
    {
        // The database itself compares by character code, which puts "aldi" and "Äpfel" after "Zoo".
        const string German = "de-x-icu";
        IOrderedQueryable<MovementSide> sorted = sort switch
        {
            "counterparty" => SortBy(side => EF.Functions.Collate(
                side.Movement.Sides.Count > 1 ? "Umbuchung" : side.Counterparty, German)),
            "account" => SortBy(side => EF.Functions.Collate(
                side.Movement.Sides
                    .OrderBy(either => either.Amount).ThenBy(either => either.AccountId)
                    .Select(either => either.Account.Name)
                    .First(),
                German)),
            "category" => SortBy(side => EF.Functions.Collate(
                side.Movement.Category!.ParentId == null
                    ? side.Movement.Category.Name
                    : side.Movement.Category.Parent!.Name + " › " + side.Movement.Category.Name,
                German)),
            "amount" => SortBy(side =>
                side.Movement.Sides.Count == 1
                    || side.Movement.Sides.Count(either => accountId.Contains(either.AccountId)) == 1
                    ? side.Amount
                    : Math.Abs(side.Amount)),
            _ => SortBy(side => side.BookingDate),
        };
        return sorted.ThenByDescending(side => side.BookingDate).ThenBy(side => side.MovementId);

        // Orders the sides by the key in the chosen direction, and puts entries without a category last when sorting by
        // category.
        IOrderedQueryable<MovementSide> SortBy<TKey>(Expression<Func<MovementSide, TKey>> key)
        {
            IOrderedQueryable<MovementSide> withoutCategoryLast =
                sides.OrderBy(side => sort == "category" && side.Movement.CategoryId == null);
            return ascending ? withoutCategoryLast.ThenBy(key) : withoutCategoryLast.ThenByDescending(key);
        }
    }

    /// <summary>
    /// Selects the categorized transactions that count as income: those whose top-level category, including its
    /// subcategories, has a surplus in the calendar month of their booking date. Must agree with the monthly report.
    /// </summary>
    /// <param name="sides">
    /// All sides in the selected accounts. No other filter may be applied, because it would change the sums.
    /// </param>
    /// <returns>The ids of the movements. All other categorized transactions are expenses.</returns>
    private static IQueryable<int> SelectCategorizedIncome(IQueryable<MovementSide> sides)
    {
        var categorized = sides
            .Where(side => side.Movement.Category != null)
            .Select(side => new
            {
                side.MovementId,
                side.Amount,
                Month = new
                {
                    CategoryId = side.Movement.Category!.ParentId ?? side.Movement.Category.Id,
                    side.BookingDate.Year,
                    side.BookingDate.Month,
                },
            });
        var surpluses = categorized
            .GroupBy(side => side.Month)
            .Where(month => month.Sum(side => side.Amount) > 0)
            .Select(month => month.Key);
        return categorized.Join(surpluses, side => side.Month, month => month, (side, _) => side.MovementId);
    }

    /// <summary>Returns everything known about one transaction or transfer.</summary>
    /// <param name="id">The number of the entry.</param>
    /// <param name="user">The logged-in user, who sees only their own entries.</param>
    /// <param name="db">The database.</param>
    /// <param name="cancellationToken">Cancels the queries.</param>
    /// <returns>
    /// The categorization and the Sides: one for a transaction, two for a transfer with the sender first. A side's
    /// AccountIbans are in the order they were added, and its Original is null while no statement of its account
    /// has shown it. 404 if the user has no such entry.
    /// </returns>
    private static async Task<IResult> GetAsync(
        int id, ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        int userId = user.GetId();
        int threshold = await GetThresholdAsync(userId, db, cancellationToken);
        var details = await db.Movements
            .Where(movement => movement.Id == id && movement.Sides.Any(side => side.Account.UserId == userId))
            .Select(movement => new
            {
                movement.Id,
                movement.CategoryId,
                movement.CategorizedBy,
                movement.Confidence,
                Uncertain = movement.Confidence != null && movement.Confidence < threshold,
                // As in the list, the account decides only if the amount is zero.
                Sides = movement.Sides
                    .OrderBy(side => side.Amount).ThenBy(side => side.AccountId)
                    .Select(side => new
                    {
                        side.AccountId,
                        AccountName = side.Account.Name,
                        AccountIbans = side.Account.Ibans
                            .OrderBy(iban => iban.Id)
                            .Select(iban => iban.Iban)
                            .ToList(),
                        side.BookingDate,
                        side.ValueDate,
                        side.Pending,
                        side.Amount,
                        side.Counterparty,
                        CounterpartyIban = side.CounterpartyIban ?? "",
                        side.Purpose,
                        side.Original,
                    })
                    .ToList(),
            })
            .SingleOrDefaultAsync(cancellationToken);
        return details is null
            ? Results.Problem("Diesen Umsatz gibt es nicht mehr.", statusCode: 404)
            : Results.Ok(details);
    }

    /// <summary>Looks up below which confidence an AI categorization is uncertain.</summary>
    /// <param name="userId">The user whose setting applies.</param>
    /// <param name="db">The database.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The threshold in percent, the default one if the user has no AI settings.</returns>
    private static async Task<int> GetThresholdAsync(
        int userId, AppDbContext db, CancellationToken cancellationToken) =>
        await db.AiSettings
            .Where(settings => settings.UserId == userId)
            .Select(settings => (int?)settings.ConfidenceThreshold)
            .SingleOrDefaultAsync(cancellationToken) ?? AiSettings.DefaultConfidenceThreshold;

    /// <summary>Records the user's choice; null removes the category.</summary>
    /// <param name="id">The id of the transaction.</param>
    /// <param name="input">The category to set, or null to remove it.</param>
    /// <param name="user">The logged-in user, who can categorize only their own transactions.</param>
    /// <param name="db">The database.</param>
    /// <param name="cancellationToken">Cancels the request, so that nothing is saved.</param>
    /// <returns>
    /// 204, 400 for an unknown category, 404 if the user has no such transaction, or 409 for a transfer.
    /// </returns>
    private static async Task<IResult> CategorizeAsync(
        int id, Assignment input, ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        int userId = user.GetId();
        // Otherwise the transaction could become a transfer, or the category disappear, between check and update.
        await using IDbContextTransaction transaction = await db.BeginExclusiveAsync(userId, cancellationToken);
        Movement? movement = await db.Movements
            .Include(m => m.Sides)
            .SingleOrDefaultAsync(
                m => m.Id == id && m.Sides.Any(side => side.Account.UserId == userId), cancellationToken);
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

    /// <summary>
    /// Merges two transactions or two half-known transfers into one transfer. Each side keeps the values of its own
    /// statement, so that later imports recognize its row.
    /// </summary>
    /// <param name="input">The two ids of the entries to merge.</param>
    /// <param name="user">The logged-in user, who can merge only their own entries.</param>
    /// <param name="db">The database.</param>
    /// <param name="cancellationToken">Cancels the queries, so that nothing is saved.</param>
    /// <returns>
    /// 204, 400 if the ids are not two different ones, 404 if an entry is gone, or 409 if they cannot be merged.
    /// </returns>
    private static async Task<IResult> MergeAsync(
        Selection input, ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        if (input.Ids is not [var firstId, var secondId] || firstId == secondId)
        {
            return Results.Problem("Bitte wähle genau zwei Einträge aus.", statusCode: 400);
        }

        int userId = user.GetId();
        await using IDbContextTransaction transaction = await db.BeginExclusiveAsync(userId, cancellationToken);
        List<Movement> movements = await db.Movements
            .Include(m => m.Sides)
            .Where(m => (m.Id == firstId || m.Id == secondId) && m.Sides.Any(side => side.Account.UserId == userId))
            .ToListAsync(cancellationToken);
        if (movements is not [var kept, var merged])
        {
            return Results.Problem("Mindestens einen der beiden Einträge gibt es nicht mehr.", statusCode: 404);
        }

        if (FindObstacle(kept, merged) is { } obstacle)
        {
            return Results.Problem(obstacle, statusCode: 409);
        }

        MovementSide moved = merged.Sides.Single(side => side.Original is not null);
        kept.RemoveCategory();
        await db.SaveChangesAsync(cancellationToken);
        // The known side replaces the unknown one of a half-known transfer.
        await db.MovementSides
            .Where(side => side.MovementId == kept.Id && side.AccountId == moved.AccountId
                && side.Account.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken);
        await db.MovementSides
            .Where(side => side.MovementId == merged.Id && side.AccountId == moved.AccountId
                && side.Account.UserId == userId)
            .ExecuteUpdateAsync(side => side.SetProperty(s => s.MovementId, kept.Id), cancellationToken);
        // A merged transaction has no side left, so this must not ask for one of the user's.
        await db.Movements
            .Where(m => m.Id == merged.Id && m.Sides.All(side => side.Account.UserId == userId))
            .ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Results.NoContent();
    }

    /// <summary>Returns why the two cannot be merged into one transfer, or null if they can.</summary>
    /// <param name="first">The first movement, with its sides loaded.</param>
    /// <param name="second">The second movement, with its sides loaded.</param>
    /// <returns>The German reason, or null if the two can be merged.</returns>
    /// <summary>Returns why the two cannot be merged into one transfer, or null if they can.</summary>
    private static string? FindObstacle(Movement first, Movement second)
    {
        if (first.Sides.Count != second.Sides.Count)
        {
            return "Ein Umsatz und eine Umbuchung können nicht zusammengeführt werden.";
        }

        MovementSide side = first.Sides[0];
        if (first.Sides.Count == 1)
        {
            MovementSide other = second.Sides[0];
            return side.AccountId == other.AccountId ? "Beide sind Umsätze desselben Kontos."
                : Math.Abs(side.Amount) != Math.Abs(other.Amount) ? "Die Beträge sind nicht gleich."
                : side.Amount != -other.Amount ? "Beide Umsätze haben dieselbe Richtung."
                // Left over from a deleted account: as the unknown side, it would lose its date, or be dropped
                // with the other.
                : side.Original is null || other.Original is null
                    ? "Mindestens einer der Umsätze stand noch in keiner Umsatzliste seines Kontos. "
                    + "Importiere sie zuerst."
                : null;
        }

        MovementSide? same = second.Sides.Find(s => s.AccountId == side.AccountId);
        if (same is null || !second.Sides.Exists(s => s.AccountId == first.Sides[1].AccountId))
        {
            return "Die Umbuchungen verbinden nicht dieselben Konten.";
        }

        MovementSide? known = first.Sides.Find(s => s.Original is not null);
        MovementSide? otherKnown = second.Sides.Find(s => s.Original is not null);
        return Math.Abs(side.Amount) != Math.Abs(same.Amount) ? "Die Beträge sind nicht gleich."
            : side.Amount != same.Amount ? "Die Umbuchungen haben nicht dieselbe Richtung."
            : first.Sides.TrueForAll(s => s.Original is not null)
                || second.Sides.TrueForAll(s => s.Original is not null)
                ? "Mindestens eine der Umbuchungen ist schon vollständig."
            : known is null || otherKnown is null || known.AccountId == otherKnown.AccountId
                ? "Die Umbuchungen ergänzen sich nicht: Jede muss die Seite kennen, die der anderen fehlt."
            : null;
    }
}
