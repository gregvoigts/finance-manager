using System.Security.Claims;
using FinanceManager.Auth;
using FinanceManager.Data;
using FinanceManager.Import;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace FinanceManager.Accounts;

/// <summary>The endpoints for the accounts of a user and their balances.</summary>
public static class AccountEndpoints
{
    private const decimal MaxBalance = 999_999_999_999.99m;

    /// <summary>What the user enters to create an account.</summary>
    /// <param name="Name">The name as typed.</param>
    /// <param name="Iban">The IBAN as typed. Null or blank means none.</param>
    /// <param name="Balance">The first reported balance in euros.</param>
    /// <param name="BalanceDate">The day at whose end the account had the balance.</param>
    private record NewAccount(string? Name, string? Iban, decimal? Balance, DateOnly? BalanceDate);

    /// <summary>What the user enters to rename an account.</summary>
    /// <param name="Name">The new name as typed.</param>
    private record AccountName(string? Name);

    /// <summary>What the user enters to report a balance.</summary>
    /// <param name="Balance">The balance in euros.</param>
    /// <param name="BalanceDate">The day at whose end the account had the balance.</param>
    private record NewBalance(decimal? Balance, DateOnly? BalanceDate);

    /// <summary>What the user enters to add an IBAN.</summary>
    /// <param name="Iban">The IBAN as typed.</param>
    private record NewIban(string? Iban);

    /// <summary>Maps the endpoints of this class.</summary>
    /// <param name="api">The group of all endpoints that need a login.</param>
    public static void MapAccounts(this IEndpointRouteBuilder api)
    {
        api.MapGet("/accounts", GetOverviewAsync);
        api.MapPost("/accounts", CreateAsync);
        api.MapPut("/accounts/{id:int}", RenameAsync);
        api.MapGet("/accounts/{id:int}/deletion", PreviewDeletionAsync);
        api.MapDelete("/accounts/{id:int}", DeleteAsync);
        api.MapPost("/accounts/{id:int}/balances", ReportBalanceAsync);
        api.MapPost("/accounts/{id:int}/ibans", AddIbanAsync);
        api.MapDelete("/accounts/{id:int}/ibans/{iban}", RemoveIbanAsync);
    }

    /// <summary>
    /// Returns the booked balances at the end of the given date. Without one, they include every booked movement.
    /// The projected balances add all pending movements, whatever their date. The gaps do not depend on the given date.
    /// </summary>
    /// <param name="user">The logged-in user, who sees only their own accounts.</param>
    /// <param name="db">The database.</param>
    /// <param name="cancellationToken">Cancels the queries.</param>
    /// <param name="date">The day of the booked balances, or null for the current ones.</param>
    /// <returns>
    /// The accounts by name, each with its IBANs in the order they were added, and the sums of the balances.
    /// </returns>
    private static async Task<object> GetOverviewAsync(
        ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken, DateOnly? date = null)
    {
        int userId = user.GetId();
        var accounts = await db.Accounts
            .Where(account => account.UserId == userId)
            .OrderBy(account => account.Name).ThenBy(account => account.Id)
            .Select(account => new
            {
                Account = account,
                Newest = account.ReportedBalances.OrderByDescending(balance => balance.Date).First(),
            })
            .Select(row => new
            {
                row.Account.Id,
                row.Account.Name,
                Ibans = row.Account.Ibans.OrderBy(iban => iban.Id).Select(iban => iban.Iban).ToList(),
                row.Newest,
                Later = row.Account.MovementSides
                    .Where(side => !side.Pending && side.BookingDate > row.Newest.Date
                        && (date == null || side.BookingDate <= date))
                    .Sum(side => side.Amount),
                Undone = row.Account.MovementSides
                    .Where(side => !side.Pending && side.BookingDate <= row.Newest.Date && side.BookingDate > date)
                    .Sum(side => side.Amount),
                Pending = row.Account.MovementSides.Where(side => side.Pending).Sum(side => side.Amount),
                LastBookingDate = row.Account.MovementSides
                    .Where(side => !side.Pending)
                    .Max(side => (DateOnly?)side.BookingDate),
            })
            .ToListAsync(cancellationToken);
        ILookup<int, BalanceGap> gaps = await BalanceGap.FindAsync(
            db.Accounts.Where(account => account.UserId == userId), cancellationToken);
        var balances = accounts.Select(account =>
        {
            decimal balance = account.Newest.Amount + account.Later - account.Undone;
            return new
            {
                account.Id,
                account.Name,
                account.Ibans,
                Balance = balance,
                ProjectedBalance = balance + account.Pending,
                BalanceDate = date
                    ?? (account.LastBookingDate > account.Newest.Date ? account.LastBookingDate : account.Newest.Date),
                ReportedBalance = account.Newest.Amount,
                ReportedDate = account.Newest.Date,
                BalanceGaps = gaps[account.Id],
            };
        }).ToList();
        return new
        {
            Accounts = balances,
            Total = balances.Sum(account => account.Balance),
            ProjectedTotal = balances.Sum(account => account.ProjectedBalance),
        };
    }

    /// <summary>Creates an account with at most one IBAN and its first reported balance.</summary>
    /// <param name="input">The account. A blank IBAN means none.</param>
    /// <param name="user">The logged-in user, who will own the account.</param>
    /// <param name="db">The database.</param>
    /// <param name="cancellationToken">Cancels the queries, so that nothing is saved.</param>
    /// <returns>204, 400 for invalid input, or 409 if the user already has the IBAN.</returns>
    private static async Task<IResult> CreateAsync(
        NewAccount input, ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        string name = input.Name?.Trim() ?? "";
        if ((Names.Check(name) ?? CheckBalance(input.Balance, input.BalanceDate)) is { } problem)
        {
            return problem;
        }

        var account = new Account
        {
            UserId = user.GetId(),
            Name = name,
            ReportedBalances =
            {
                new ReportedBalance { Date = input.BalanceDate!.Value, Amount = input.Balance!.Value },
            },
        };
        if (!string.IsNullOrWhiteSpace(input.Iban))
        {
            var iban = new AccountIban { Iban = input.Iban };
            if (!Account.IsValidIban(iban.Iban))
            {
                return InvalidIban();
            }

            account.Ibans.Add(iban);
        }

        // An import running at the same time could otherwise add transactions that the conversion does not see.
        await using IDbContextTransaction transaction = await db.BeginExclusiveAsync(account.UserId, cancellationToken);
        if (await AddAsync(db, account, cancellationToken) is { } conflict)
        {
            return conflict;
        }

        await transaction.CommitAsync(cancellationToken);
        return Results.NoContent();
    }

    /// <summary>
    /// Saves a new account and turns the existing transactions with its IBAN into transfers, which have no category.
    /// Call it within <see cref="AppDbContext.BeginExclusiveAsync"/>.
    /// </summary>
    /// <param name="db">The database.</param>
    /// <param name="account">The new account with its IBAN, if it has one.</param>
    /// <param name="cancellationToken">Cancels the queries.</param>
    /// <returns>Null, or a problem if the user already has an account with the same IBAN.</returns>
    public static async Task<IResult?> AddAsync(AppDbContext db, Account account, CancellationToken cancellationToken)
    {
        db.Accounts.Add(account);
        return await SaveIbanConvertAndMergeAsync(db, account, account.Ibans.SingleOrDefault(), cancellationToken);
    }

    /// <summary>
    /// Adds an IBAN to an account and turns the existing transactions with it into transfers, which have no category.
    /// Movements that the statements of both accounts have shown separately become one transfer.
    /// </summary>
    /// <param name="id">The number of the account.</param>
    /// <param name="input">The IBAN in any spelling.</param>
    /// <param name="user">The logged-in user, who can change only their own accounts.</param>
    /// <param name="db">The database.</param>
    /// <param name="cancellationToken">Cancels the queries, so that nothing is saved.</param>
    /// <returns>
    /// 204, 400 for an invalid IBAN, 404 if the user has no such account, or 409 if any account of the user already
    /// has the IBAN.
    /// </returns>
    private static async Task<IResult> AddIbanAsync(
        int id, NewIban input, ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        var iban = new AccountIban { Iban = input.Iban ?? "" };
        if (!Account.IsValidIban(iban.Iban))
        {
            return InvalidIban();
        }

        int userId = user.GetId();
        // An import running at the same time could otherwise add transactions that the conversion does not see.
        await using IDbContextTransaction transaction = await db.BeginExclusiveAsync(userId, cancellationToken);
        Account? account = await db.Accounts
            .Include(known => known.Ibans)
            .SingleOrDefaultAsync(known => known.Id == id && known.UserId == userId, cancellationToken);
        if (account is null)
        {
            return AccountNotFound();
        }

        account.Ibans.Add(iban);
        if (await SaveIbanConvertAndMergeAsync(db, account, iban, cancellationToken) is { } conflict)
        {
            return conflict;
        }

        await transaction.CommitAsync(cancellationToken);
        return Results.NoContent();
    }

    /// <summary>
    /// Saves the pending changes, among them an account's new IBAN, and turns the transactions of the user's other
    /// accounts that name this IBAN into transfers with this account. Those that this account's statement has already
    /// shown as half-known transfers are merged with them.
    /// </summary>
    /// <param name="db">The database, which already tracks the account and the IBAN.</param>
    /// <param name="account">The account that gets the IBAN.</param>
    /// <param name="iban">The new IBAN, or null if the account is created without one.</param>
    /// <param name="cancellationToken">Cancels the queries.</param>
    /// <returns>Null, or a problem if any account of the user already has the IBAN.</returns>
    private static async Task<IResult?> SaveIbanConvertAndMergeAsync(
        AppDbContext db, Account account, AccountIban? iban, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Results.Problem("Es gibt schon ein Konto mit dieser IBAN.", statusCode: 409);
        }

        if (iban is null)
        {
            return null;
        }

        List<MovementSide> known = await db.MovementSides
            .Where(side => side.Account.UserId == account.UserId
                && side.AccountId != account.Id
                && side.CounterpartyIban == iban.Iban
                && side.Movement.Sides.Count == 1)
            .Include(side => side.Account.Ibans)
            .Include(side => side.Movement)
            .OrderBy(side => side.MovementId)
            .ToListAsync(cancellationToken);
        HashSet<MovementSide> merged = await MergeDuplicatesAsync(db, account, known, cancellationToken);
        foreach (MovementSide side in known.Where(side => !merged.Contains(side)))
        {
            side.Movement.Sides.Add(MovementSide.CreateUnknown(account, side));
            side.Movement.RemoveCategory();
        }

        await db.SaveChangesAsync(cancellationToken);
        return null;
    }

    /// <summary>
    /// Removes an IBAN from an account. Transfers whose other side names it become transactions of the other account
    /// without a category, unless a statement of this account has shown them too.
    /// </summary>
    /// <param name="id">The number of the account.</param>
    /// <param name="iban">The IBAN in any spelling.</param>
    /// <param name="user">The logged-in user, who can change only their own accounts.</param>
    /// <param name="db">The database.</param>
    /// <param name="cancellationToken">Cancels the queries, so that nothing is changed.</param>
    /// <returns>204, or 404 if the user has no such account or the account does not have the IBAN.</returns>
    private static async Task<IResult> RemoveIbanAsync(
        int id, string iban, ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        string removed = Account.NormalizeIban(iban);
        int userId = user.GetId();
        await using IDbContextTransaction transaction = await db.BeginExclusiveAsync(userId, cancellationToken);
        int deleted = await db.AccountIbans
            .Where(known => known.AccountId == id && known.UserId == userId && known.Iban == removed)
            .ExecuteDeleteAsync(cancellationToken);
        if (deleted == 0)
        {
            return Results.Problem("Dieses Konto hat diese IBAN nicht.", statusCode: 404);
        }

        // Without this side, the transfer is a transaction. It has no category, because no transfer has one.
        await db.MovementSides
            .Where(side => side.AccountId == id
                && side.Account.UserId == userId
                && side.Original == null
                && side.Movement.Sides.Any(other => other.AccountId != id && other.CounterpartyIban == removed))
            .ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Results.NoContent();
    }

    /// <summary>
    /// Merges transactions of other accounts into the half-known transfers that only the given account's statement has
    /// shown, if both are the same movement. The nearest dates win, and each entry is used once. Each side keeps the
    /// values of its own statement, so that later imports recognize its row. Does not save the changes yet.
    /// </summary>
    /// <param name="db">The database, which tracks the transactions.</param>
    /// <param name="account">The account that the transactions name.</param>
    /// <param name="transactions">The only sides of the transactions, with their movements loaded.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>
    /// Those of <paramref name="transactions"/> that were merged and whose movements will be deleted.
    /// </returns>
    private static async Task<HashSet<MovementSide>> MergeDuplicatesAsync(
        AppDbContext db, Account account, List<MovementSide> transactions, CancellationToken cancellationToken)
    {
        List<MovementSide> unknownSides = await db.MovementSides
            .Where(side => side.Account.UserId == account.UserId
                && side.AccountId != account.Id
                && side.Original == null
                && side.Movement.Sides.Any(other => other.AccountId == account.Id && other.Original != null))
            .OrderBy(side => side.MovementId)
            .ToListAsync(cancellationToken);
        // An unknown side has the date of the known one. A transaction left over from a deleted account has no row of
        // its own statement that could complete a transfer.
        IEnumerable<(MovementSide Transaction, MovementSide Unknown)> pairs = transactions
            .Where(side => side.Original is not null)
            .Join(
                unknownSides,
                side => (side.AccountId, side.Amount),
                side => (side.AccountId, side.Amount),
                (transaction, unknown) => (Transaction: transaction, Unknown: unknown))
            .Where(pair => DaysApart(pair) <= StatementMatcher.MaxTransferDays)
            .OrderBy(DaysApart);
        var merged = new HashSet<MovementSide>();
        foreach ((MovementSide transaction, MovementSide unknown) in StatementMatcher.UseOnce(pairs))
        {
            merged.Add(transaction);
            PropertyValues values = db.Entry(transaction).CurrentValues.Clone();
            values[nameof(MovementSide.MovementId)] = unknown.MovementId;
            db.Entry(unknown).CurrentValues.SetValues(values);
            db.Movements.Remove(transaction.Movement);
        }

        return merged;

        /// <summary>Compares the booking dates of a pair.</summary>
        /// <param name="pair">The two sides.</param>
        /// <returns>The number of days between them, never negative.</returns>
        static int DaysApart((MovementSide Transaction, MovementSide Unknown) pair) =>
            StatementMatcher.DaysApart(pair.Transaction.BookingDate, pair.Unknown.BookingDate);
    }

    /// <summary>Renames an account.</summary>
    /// <param name="id">The number of the account.</param>
    /// <param name="input">The new name.</param>
    /// <param name="user">The logged-in user, who can change only their own accounts.</param>
    /// <param name="db">The database.</param>
    /// <param name="cancellationToken">Cancels the query, so that nothing is changed.</param>
    /// <returns>204, 400 for an invalid name, or 404 if the user has no such account.</returns>
    private static async Task<IResult> RenameAsync(
        int id, AccountName input, ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        string name = input.Name?.Trim() ?? "";
        if (Names.Check(name) is { } problem)
        {
            return problem;
        }

        int userId = user.GetId();
        int renamed = await db.Accounts
            .Where(account => account.Id == id && account.UserId == userId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(account => account.Name, name), cancellationToken);
        return renamed == 0 ? AccountNotFound() : Results.NoContent();
    }

    /// <summary>
    /// Returns how many transactions <see cref="DeleteAsync"/> would delete and how many transfers it would convert.
    /// </summary>
    /// <param name="id">The number of the account.</param>
    /// <param name="user">The logged-in user, who sees only their own accounts.</param>
    /// <param name="db">The database.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>Both numbers, or 404 if the user has no such account.</returns>
    private static async Task<IResult> PreviewDeletionAsync(
        int id, ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        int userId = user.GetId();
        var counts = await db.Accounts
            .Where(account => account.Id == id && account.UserId == userId)
            .Select(account => new
            {
                Transactions = account.MovementSides.Count(side => side.Movement.Sides.Count == 1),
                Transfers = account.MovementSides.Count(side => side.Movement.Sides.Count > 1),
            })
            .SingleOrDefaultAsync(cancellationToken);
        return counts is null ? AccountNotFound() : Results.Ok(counts);
    }

    /// <summary>
    /// Deletes an account with its transactions. A transfer loses only this account's side, which makes it a
    /// transaction of the other account. The account's IBANs can then be used again.
    /// </summary>
    /// <param name="id">The number of the account.</param>
    /// <param name="user">The logged-in user, who can delete only their own accounts.</param>
    /// <param name="db">The database.</param>
    /// <param name="cancellationToken">Cancels the queries, so that nothing is deleted.</param>
    /// <returns>204, or 404 if the user has no such account.</returns>
    private static async Task<IResult> DeleteAsync(
        int id, ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        int userId = user.GetId();
        await using IDbContextTransaction transaction = await db.BeginExclusiveAsync(userId, cancellationToken);
        await db.Movements
            .Where(movement => movement.Sides.Count == 1
                && movement.Sides.Any(side => side.AccountId == id && side.Account.UserId == userId))
            .ExecuteDeleteAsync(cancellationToken);
        // The database deletes the account's IBANs, sides and reported balances with it.
        int deleted = await db.Accounts
            .Where(account => account.Id == id && account.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return deleted == 0 ? AccountNotFound() : Results.NoContent();
    }

    /// <summary>
    /// Adds a balance that the user read at the bank. A second one for the same date corrects the first.
    /// </summary>
    /// <param name="id">The number of the account.</param>
    /// <param name="input">The balance and its date.</param>
    /// <param name="user">The logged-in user, who can change only their own accounts.</param>
    /// <param name="db">The database.</param>
    /// <param name="cancellationToken">Cancels the queries, so that nothing is saved.</param>
    /// <returns>204, 400 for an invalid balance or date, or 404 if the user has no such account.</returns>
    private static async Task<IResult> ReportBalanceAsync(
        int id, NewBalance input, ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        if (CheckBalance(input.Balance, input.BalanceDate) is { } problem)
        {
            return problem;
        }

        int userId = user.GetId();
        await using IDbContextTransaction transaction = await db.BeginExclusiveAsync(userId, cancellationToken);
        if (!await SaveBalanceAsync(db, userId, id, input.BalanceDate!.Value, input.Balance!.Value, cancellationToken))
        {
            return AccountNotFound();
        }

        await transaction.CommitAsync(cancellationToken);
        return Results.NoContent();
    }

    /// <summary>
    /// Adds a reported balance. A second one for the same date corrects the first. Call it within
    /// <see cref="AppDbContext.BeginExclusiveAsync"/>, because the account could otherwise be deleted at the same
    /// moment.
    /// </summary>
    /// <param name="db">The database.</param>
    /// <param name="userId">The user who must own the account.</param>
    /// <param name="accountId">The number of the account.</param>
    /// <param name="date">The day at whose end the account had the balance.</param>
    /// <param name="amount">The balance in euros.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>Whether the balance was saved. False if the user has no such account.</returns>
    public static async Task<bool> SaveBalanceAsync(
        AppDbContext db, int userId, int accountId, DateOnly date, decimal amount, CancellationToken cancellationToken)
    {
        int saved = await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "ReportedBalances" ("AccountId", "Date", "Amount")
            SELECT "Id", {date}, {amount} FROM "Accounts" WHERE "Id" = {accountId} AND "UserId" = {userId}
            ON CONFLICT ("AccountId", "Date") DO UPDATE SET "Amount" = EXCLUDED."Amount"
            """,
            cancellationToken);
        return saved > 0;
    }

    /// <summary>Refuses an IBAN whose format is wrong.</summary>
    /// <returns>A problem with the status 400.</returns>
    private static IResult InvalidIban() => Results.Problem("Die IBAN ist ungültig.", statusCode: 400);

    /// <summary>Refuses an account that the user does not have.</summary>
    /// <returns>A problem with the status 404.</returns>
    private static IResult AccountNotFound() => Results.Problem("Dieses Konto gibt es nicht.", statusCode: 404);

    /// <summary>Checks a balance that the user entered.</summary>
    /// <param name="balance">The balance in euros.</param>
    /// <param name="date">Its date, which must not be in the future.</param>
    /// <returns>Null if both are valid, otherwise a problem with the status 400.</returns>
    private static IResult? CheckBalance(decimal? balance, DateOnly? date)
    {
        if (balance is not { } amount || Math.Abs(amount) > MaxBalance || amount != Math.Round(amount, 2))
        {
            return Results.Problem(
                "Der Kontostand muss ein Betrag mit höchstens zwei Nachkommastellen sein.", statusCode: 400);
        }

        if (date is not { } day || ReportedBalance.IsInFuture(day))
        {
            return Results.Problem(
                "Der Kontostand braucht ein Datum, das nicht in der Zukunft liegt.", statusCode: 400);
        }

        return null;
    }
}
