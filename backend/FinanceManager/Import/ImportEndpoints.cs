using System.Security.Claims;
using FinanceManager.Accounts;
using FinanceManager.Auth;
using FinanceManager.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FinanceManager.Import;

public static class ImportEndpoints
{
    // The import page checks the same limit.
    private const int MaxMegabytes = 5;

    public static void MapImport(this IEndpointRouteBuilder api)
    {
        // The SameSite=Strict session cookie already keeps other sites from posting this form.
        api.MapPost("/import", ImportAsync).DisableAntiforgery();
    }

    /// <summary>
    /// Imports a statement completely or not at all. If its account is unknown and no name is given for it, nothing is
    /// saved and the answer contains the IBAN, so that the user can be asked for a name.
    /// </summary>
    private static async Task<IResult> ImportAsync(
        IFormFile? file, [FromForm] string? accountName, ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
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
        catch (InvalidStatementException e)
        {
            return Results.Problem(e.Message, statusCode: 400);
        }

        var userId = user.GetId();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // Holds until the transaction ends, so that a user's imports run one at a time.
        await db.Database.ExecuteSqlAsync(
            $"""SELECT 1 FROM "Users" WHERE "Id" = {userId} FOR NO KEY UPDATE""", cancellationToken);

        var account = await db.Accounts.SingleOrDefaultAsync(
            a => a.UserId == userId && a.Iban == statement.Iban, cancellationToken);
        if (account is null)
        {
            if (accountName is null)
            {
                return Results.Ok(new { UnknownIban = statement.Iban });
            }

            account = new Account { UserId = userId, Name = accountName.Trim(), Iban = statement.Iban };
            if ((AccountEndpoints.CheckName(account.Name) ?? await AccountEndpoints.AddAsync(db, account, cancellationToken))
                is { } problem)
            {
                return problem;
            }
        }

        await AccountEndpoints.SaveBalanceAsync(
            db, userId, account.Id, statement.BalanceDate, statement.Balance, cancellationToken);
        var summary = await SaveRowsAsync(db, account, statement, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Results.Ok(summary);
    }

    /// <summary>Matches the rows with the known movements, adds the remaining ones and returns the summary.</summary>
    private static async Task<object> SaveRowsAsync(
        AppDbContext db, Account account, Statement statement, CancellationToken cancellationToken)
    {
        // Equal rows have equal booking dates, so other booked movements cannot match.
        var first = statement.Rows.Select(row => row.BookingDate).DefaultIfEmpty().Min();
        var last = statement.Rows.Select(row => row.BookingDate).DefaultIfEmpty().Max();
        var known = await db.MovementSides
            .Where(side => side.AccountId == account.Id
                && (side.Pending || (side.BookingDate >= first && side.BookingDate <= last)))
            .Include(side => side.Movement)
            .OrderBy(side => side.MovementId)
            .ToListAsync(cancellationToken);

        // The order of the steps matters: each takes only what the previous ones left over.
        var matcher = new StatementMatcher(statement.Rows, known);
        matcher.MatchKnown();
        // An old statement could bring back movements that have since been booked or dropped.
        var isOld = statement.BalanceDate < account.NewestStatementDate;
        var skippedPending = isOld ? matcher.Rows.RemoveAll(row => row.Pending) : 0;
        matcher.MatchPending();

        List<MovementSide> dropped = isOld ? [] : matcher.Sides.FindAll(side =>
            side.Pending && side.BookingDate >= statement.From && side.BookingDate <= statement.To);
        db.Movements.RemoveRange(dropped.Select(side => side.Movement));
        if (!isOld)
        {
            account.NewestStatementDate = statement.BalanceDate;
        }

        var newlyBooked = 0;
        // A booked movement is final and never becomes pending again.
        foreach (var (row, side) in matcher.Matches.Where(match => match.Side.Pending))
        {
            newlyBooked += row.Pending ? 0 : 1;
            // Copies the row's values to the columns of the same name.
            db.Entry(side).CurrentValues.SetValues(row);
        }

        db.Movements.AddRange(matcher.Rows.Select(row => new Movement
        {
            Sides =
            {
                new MovementSide
                {
                    AccountId = account.Id,
                    BookingDate = row.BookingDate,
                    ValueDate = row.ValueDate,
                    Pending = row.Pending,
                    Amount = row.Amount,
                    Counterparty = row.Counterparty,
                    CounterpartyIban = row.CounterpartyIban,
                    Purpose = row.Purpose,
                    Original = row.Original,
                },
            },
        }));
        await db.SaveChangesAsync(cancellationToken);
        return new
        {
            AccountName = account.Name,
            New = matcher.Rows.Count,
            AlreadyKnown = matcher.Matches.Count - newlyBooked,
            NewlyBooked = newlyBooked,
            SkippedPending = skippedPending,
            DroppedPending = dropped.Select(side => new { side.BookingDate, side.Counterparty, side.Purpose, side.Amount }),
        };
    }
}
