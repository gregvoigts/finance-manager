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
            if (statement.Rows.Find(row => row.Pending) is { } pending)
            {
                throw new InvalidStatementException(pending.Line, "Vorgemerkte Umsätze können noch nicht importiert werden.");
            }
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
        var newRows = await SaveRowsAsync(db, account, statement.Rows, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Results.Ok(new
        {
            AccountName = account.Name,
            New = newRows,
            AlreadyKnown = statement.Rows.Count - newRows,
        });
    }

    /// <summary>Adds the rows that are not known yet and returns their number.</summary>
    private static async Task<int> SaveRowsAsync(
        AppDbContext db, Account account, List<StatementRow> rows, CancellationToken cancellationToken)
    {
        // Equal rows have equal booking dates, so older and newer movements cannot match.
        var first = rows.Select(row => row.BookingDate).DefaultIfEmpty().Min();
        var last = rows.Select(row => row.BookingDate).DefaultIfEmpty().Max();
        var known = await db.MovementSides
            .Where(side => side.AccountId == account.Id && side.BookingDate >= first && side.BookingDate <= last)
            .Select(side => side.Original)
            .ToListAsync(cancellationToken);

        var newRows = StatementMatcher.ExceptKnown(rows, known);
        db.Movements.AddRange(newRows.Select(row => new Movement
        {
            Sides =
            {
                new MovementSide
                {
                    AccountId = account.Id,
                    BookingDate = row.BookingDate,
                    ValueDate = row.ValueDate,
                    Amount = row.Amount,
                    Counterparty = row.Counterparty,
                    CounterpartyIban = row.CounterpartyIban,
                    Purpose = row.Purpose,
                    Original = row.Original,
                },
            },
        }));
        await db.SaveChangesAsync(cancellationToken);
        return newRows.Count;
    }
}
