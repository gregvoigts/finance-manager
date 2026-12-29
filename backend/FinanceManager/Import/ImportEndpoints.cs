using System.Security.Claims;
using FinanceManager.Accounts;
using FinanceManager.Ai;
using FinanceManager.Auth;
using FinanceManager.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace FinanceManager.Import;

/// <summary>The endpoint that imports statements.</summary>
public static class ImportEndpoints
{
    // The import page checks the same limit.
    private const int MaxMegabytes = 5;

    /// <summary>Maps the endpoint of this class.</summary>
    /// <param name="api">The group of all endpoints that need a login.</param>
    public static void MapImport(this IEndpointRouteBuilder api)
    {
        // The SameSite=Strict session cookie already keeps other sites from posting this form.
        api.MapPost("/import", ImportAsync).DisableAntiforgery();
    }

    /// <summary>
    /// Imports a statement completely or not at all. If its account is unknown and no name is given for it, nothing is
    /// saved and the answer contains the IBAN, so that the user can be asked for a name.
    /// </summary>
    /// <param name="file">The statement as downloaded from the bank.</param>
    /// <param name="accountName">The name for a new account, or null to be asked for one if needed.</param>
    /// <param name="user">The logged-in user, who owns the account.</param>
    /// <param name="db">The database.</param>
    /// <param name="categorization">Categorizes the new transactions afterwards.</param>
    /// <param name="cancellationToken">Cancels the import, so that nothing is saved.</param>
    /// <returns>The summary or the unknown IBAN, or a problem with a message for the user.</returns>
    private static async Task<IResult> ImportAsync(
        IFormFile? file, [FromForm] string? accountName, ClaimsPrincipal user, AppDbContext db,
        CategorizationRunner categorization, CancellationToken cancellationToken)
    {
        if (file is null)
        {
            return Results.Problem("Bitte wähle eine Umsatzliste aus.", statusCode: 400);
        }

        if (file.Length > MaxMegabytes * 1024 * 1024)
        {
            return Results.Problem($"Die Datei ist größer als {MaxMegabytes} MB.", statusCode: 413);
        }

        using var content = new MemoryStream();
        await file.CopyToAsync(content, cancellationToken);
        Statement statement;
        try
        {
            statement = StatementParser.Parse(content.ToArray());
        }
        catch (InvalidStatementException exception)
        {
            return Results.Problem(exception.Message, statusCode: 400);
        }

        int userId = user.GetId();
        await using IDbContextTransaction transaction = await db.BeginExclusiveAsync(userId, cancellationToken);

        Account? account = await db.Accounts
            .Include(known => known.Ibans)
            .SingleOrDefaultAsync(
                known => known.UserId == userId && known.Ibans.Any(iban => iban.Iban == statement.Iban),
                cancellationToken);
        if (account is null)
        {
            if (accountName is null)
            {
                return Results.Ok(new { UnknownIban = statement.Iban });
            }

            account = new Account
            {
                UserId = userId,
                Name = accountName.Trim(),
                Ibans = { new AccountIban { Iban = statement.Iban } },
            };
            if ((Names.Check(account.Name) ?? await AccountEndpoints.AddAsync(db, account, cancellationToken))
                is { } problem)
            {
                return problem;
            }
        }

        await AccountEndpoints.SaveBalanceAsync(
            db, userId, account.Id, statement.BalanceDate, statement.Balance, cancellationToken);
        object summary = await SaveRowsAsync(db, account, statement, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        categorization.Start(userId);
        return Results.Ok(summary);
    }

    /// <summary>Matches the rows with the known movements, adds the remaining ones and saves everything.</summary>
    /// <param name="db">The database.</param>
    /// <param name="account">The statement's account with its IBANs.</param>
    /// <param name="statement">The statement.</param>
    /// <param name="cancellationToken">Cancels the queries.</param>
    /// <returns>The summary for the user.</returns>
    private static async Task<object> SaveRowsAsync(
        AppDbContext db, Account account, Statement statement, CancellationToken cancellationToken)
    {
        // Equal rows have equal booking dates, so other booked movements cannot match.
        DateOnly first = statement.Rows.Select(row => row.BookingDate).DefaultIfEmpty().Min();
        DateOnly last = statement.Rows.Select(row => row.BookingDate).DefaultIfEmpty().Max();
        List<MovementSide> sides = await db.MovementSides
            .Where(side => side.AccountId == account.Id && side.Account.UserId == account.UserId
                && (side.Pending || side.Original == null || (side.BookingDate >= first && side.BookingDate <= last)))
            .Include(side => side.Movement.Sides).ThenInclude(side => side.Account)
            .OrderBy(side => side.MovementId)
            .ToListAsync(cancellationToken);

        // The order of the steps matters: each takes only what the previous ones left over.
        var matcher = new StatementMatcher(statement.Rows, sides);
        matcher.MatchKnown();
        // An old statement could bring back movements that have since been booked or dropped.
        bool isOld = statement.BalanceDate < account.NewestStatementDate;
        int skippedPending = isOld ? matcher.Rows.RemoveAll(row => row.Pending) : 0;
        // Nor can it contain a movement that was announced only after its balance date.
        matcher.MatchPending(isOld ? statement.BalanceDate : DateOnly.MaxValue);

        /// <summary>Finds the pending sides that the statement should contain but does not.</summary>
        /// <returns>Those of the sides not matched so far. Empty for an old statement, which cannot tell.</returns>
        List<MovementSide> FindMissing() => isOld ? [] : matcher.Sides.FindAll(side =>
            side.Pending && side.BookingDate >= statement.From && side.BookingDate <= statement.To);
        var dropped = new List<MovementSide>();
        foreach (MovementSide side in FindMissing().Where(side => side.Original is not null))
        {
            // Becoming unknown again before step 3 lets a row of this statement complete the side anew.
            if (OtherSide(side) is { Original: not null } other)
            {
                side.Mirror(other);
            }
            else
            {
                dropped.Add(side);
                matcher.Sides.Remove(side);
                db.Movements.Remove(side.Movement);
            }
        }

        if (!isOld)
        {
            account.NewestStatementDate = statement.BalanceDate;
        }

        Dictionary<string, Account> accounts = await db.Accounts
            .Where(owner => owner.UserId == account.UserId)
            .SelectMany(owner => owner.Ibans, (owner, iban) => new { Account = owner, iban.Iban })
            .ToDictionaryAsync(owner => owner.Iban, owner => owner.Account, cancellationToken);
        int earlierMatches = matcher.Matches.Count;
        matcher.MatchTransfers(accounts);
        // Deleting the other account leaves a transaction that this account's statements have not shown yet.
        int completedTransfers = matcher.Matches.Skip(earlierMatches).Count(match => OtherSide(match.Side) is not null);

        // No existing account's statement has shown these, so without this they could stay pending forever.
        foreach (MovementSide side in FindMissing()
            .Where(side => side.Original is null && OtherSide(side) is not { Original: not null }))
        {
            dropped.Add(side);
            db.Movements.Remove(side.Movement);
        }

        int newlyBooked = 0;
        // A booked movement is final and never becomes pending again.
        foreach ((StatementRow row, MovementSide side) in matcher.Matches
            .Where(match => match.Side.Pending || match.Side.Original is null))
        {
            newlyBooked += row.Pending || side.Original is null ? 0 : 1;
            Copy(db, row, side);
            if (OtherSide(side) is { Original: null } unknown)
            {
                unknown.Mirror(side);
            }
        }

        (int newTransactions, int newTransfers) = AddNew(db, account, matcher.Rows, accounts);
        await db.SaveChangesAsync(cancellationToken);
        ILookup<int, BalanceGap> gaps = await BalanceGap.FindAsync(
            db.Accounts.Where(known => known.Id == account.Id && known.UserId == account.UserId), cancellationToken);
        return new
        {
            AccountName = account.Name,
            New = newTransactions,
            AlreadyKnown = matcher.Matches.Count - completedTransfers - newlyBooked,
            NewlyBooked = newlyBooked,
            SkippedPending = skippedPending,
            // Rows that were not known before and complete or create a transfer.
            Transfers = completedTransfers + newTransfers,
            DroppedPending = dropped.Select(
                side => new { side.BookingDate, side.Counterparty, side.Purpose, side.Amount }),
            BalanceGaps = gaps[account.Id],
        };
    }

    /// <summary>
    /// Adds a movement for each row that matched none: a half-known transfer if it names an IBAN of another account,
    /// otherwise a transaction. Does not save them yet.
    /// </summary>
    /// <param name="db">The database.</param>
    /// <param name="account">The statement's account with its IBANs.</param>
    /// <param name="rows">The rows to add.</param>
    /// <param name="accounts">All accounts of the user by each of their IBANs.</param>
    /// <returns>The number of new transactions and of new transfers.</returns>
    private static (int Transactions, int Transfers) AddNew(
        AppDbContext db, Account account, List<StatementRow> rows, Dictionary<string, Account> accounts)
    {
        int transfers = 0;
        foreach (StatementRow row in rows)
        {
            var side = new MovementSide { Account = account, Counterparty = "", CounterpartyIban = "", Purpose = "" };
            Copy(db, row, side);
            var movement = new Movement { Sides = { side } };
            if (accounts.TryGetValue(row.CounterpartyIban, out Account? other) && other.Id != account.Id)
            {
                movement.Sides.Add(MovementSide.CreateUnknown(other, side));
                transfers++;
            }

            db.Movements.Add(movement);
        }

        return (rows.Count - transfers, transfers);
    }

    /// <summary>Copies the row's values to the properties of the same name. Does not save them yet.</summary>
    /// <param name="db">The database.</param>
    /// <param name="row">The row to copy.</param>
    /// <param name="side">The side of the statement's account that the row shows.</param>
    private static void Copy(AppDbContext db, StatementRow row, MovementSide side) =>
        db.Entry(side).CurrentValues.SetValues(row);

    /// <summary>Finds the side of the other account of a transfer.</summary>
    /// <param name="side">One side, with all sides of its movement loaded.</param>
    /// <returns>The other side, or null for a transaction.</returns>
    private static MovementSide? OtherSide(MovementSide side) => side.Movement.Sides.Find(other => other != side);
}
