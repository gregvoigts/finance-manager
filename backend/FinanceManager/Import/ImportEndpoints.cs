using System.Security.Claims;
using FinanceManager.Accounts;
using FinanceManager.Ai;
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
        IFormFile? file, [FromForm] string? accountName, ClaimsPrincipal user, AppDbContext db, CategorizationRunner categorization,
        CancellationToken cancellationToken)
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
        await using var transaction = await db.BeginExclusiveAsync(userId, cancellationToken);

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
        categorization.Start(userId);
        return Results.Ok(summary);
    }

    /// <summary>Matches the rows with the known movements, adds the remaining ones and returns the summary.</summary>
    private static async Task<object> SaveRowsAsync(
        AppDbContext db, Account account, Statement statement, CancellationToken cancellationToken)
    {
        // Equal rows have equal booking dates, so other booked movements cannot match.
        var first = statement.Rows.Select(row => row.BookingDate).DefaultIfEmpty().Min();
        var last = statement.Rows.Select(row => row.BookingDate).DefaultIfEmpty().Max();
        var sides = await db.MovementSides
            .Where(side => side.AccountId == account.Id
                && (side.Pending || side.Original == null || (side.BookingDate >= first && side.BookingDate <= last)))
            .Include(side => side.Movement.Sides).ThenInclude(side => side.Account)
            .OrderBy(side => side.MovementId)
            .ToListAsync(cancellationToken);

        // The order of the steps matters: each takes only what the previous ones left over.
        var matcher = new StatementMatcher(statement.Rows, sides);
        matcher.MatchKnown();
        // An old statement could bring back movements that have since been booked or dropped.
        var isOld = statement.BalanceDate < account.NewestStatementDate;
        var skippedPending = isOld ? matcher.Rows.RemoveAll(row => row.Pending) : 0;
        // Nor can it contain a movement that was announced only after its balance date.
        matcher.MatchPending(isOld ? statement.BalanceDate : DateOnly.MaxValue);

        List<MovementSide> FindMissing() => isOld ? [] : matcher.Sides.FindAll(side =>
            side.Pending && side.BookingDate >= statement.From && side.BookingDate <= statement.To);
        var dropped = new List<MovementSide>();
        foreach (var side in FindMissing().Where(side => side.Original is not null))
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

        var known = matcher.Matches.Count;
        matcher.MatchTransfers();
        // Deleting the other account leaves a transaction that this account's statements have not shown yet.
        var transfers = matcher.Matches.Skip(known).Count(match => OtherSide(match.Side) is not null);
        known = matcher.Matches.Count - transfers;

        // No existing account's statement has shown these, so without this they could stay pending forever.
        foreach (var side in FindMissing().Where(side => side.Original is null && OtherSide(side) is not { Original: not null }))
        {
            dropped.Add(side);
            db.Movements.Remove(side.Movement);
        }

        var newlyBooked = 0;
        // A booked movement is final and never becomes pending again.
        foreach (var (row, side) in matcher.Matches.Where(match => match.Side.Pending || match.Side.Original is null))
        {
            newlyBooked += row.Pending || side.Original is null ? 0 : 1;
            // Copies the row's values to the columns of the same name.
            db.Entry(side).CurrentValues.SetValues(row);
            if (OtherSide(side) is { Original: null } unknown)
            {
                unknown.Mirror(side);
            }
        }

        var otherAccounts = await db.Accounts
            .Where(other => other.UserId == account.UserId && other.Id != account.Id && other.Iban != null)
            .ToDictionaryAsync(other => other.Iban!, cancellationToken);
        var newTransactions = 0;
        foreach (var row in matcher.Rows)
        {
            var side = new MovementSide
            {
                Account = account,
                BookingDate = row.BookingDate,
                ValueDate = row.ValueDate,
                Pending = row.Pending,
                Amount = row.Amount,
                Counterparty = row.Counterparty,
                CounterpartyIban = row.CounterpartyIban,
                Purpose = row.Purpose,
                Original = row.Original,
            };
            var movement = new Movement { Sides = { side } };
            if (otherAccounts.TryGetValue(row.CounterpartyIban, out var other))
            {
                movement.Sides.Add(MovementSide.CreateUnknown(other, side));
                transfers++;
            }
            else
            {
                newTransactions++;
            }

            db.Movements.Add(movement);
        }

        await db.SaveChangesAsync(cancellationToken);
        var gaps = await BalanceGap.FindAsync(db.Accounts.Where(a => a.Id == account.Id), cancellationToken);
        return new
        {
            AccountName = account.Name,
            New = newTransactions,
            AlreadyKnown = known - newlyBooked,
            NewlyBooked = newlyBooked,
            SkippedPending = skippedPending,
            // Rows that were not known before and complete or create a transfer.
            Transfers = transfers,
            DroppedPending = dropped.Select(side => new { side.BookingDate, side.Counterparty, side.Purpose, side.Amount }),
            BalanceGaps = gaps[account.Id],
        };
    }

    /// <summary>Null for a transaction.</summary>
    private static MovementSide? OtherSide(MovementSide side) => side.Movement.Sides.Find(other => other != side);
}
