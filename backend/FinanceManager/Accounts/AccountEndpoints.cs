using System.Security.Claims;
using System.Text.RegularExpressions;
using FinanceManager.Auth;
using FinanceManager.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FinanceManager.Accounts;

public static partial class AccountEndpoints
{
    private const int MaxNameLength = 100;
    private const decimal MaxBalance = 999_999_999_999.99m;

    private record NewAccount(string? Name, string? Iban, decimal? Balance, DateOnly? BalanceDate);

    private record AccountName(string? Name);

    private record NewBalance(decimal? Balance, DateOnly? BalanceDate);

    public static void MapAccounts(this IEndpointRouteBuilder api)
    {
        api.MapGet("/accounts", GetOverviewAsync);
        api.MapPost("/accounts", CreateAsync);
        api.MapPut("/accounts/{id:int}", RenameAsync);
        api.MapPost("/accounts/{id:int}/balances", ReportBalanceAsync);
    }

    private static async Task<object> GetOverviewAsync(
        ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        var userId = user.GetId();
        var accounts = await db.Accounts
            .Where(account => account.UserId == userId)
            .OrderBy(account => account.Name).ThenBy(account => account.Id)
            .Select(account => new
            {
                account.Id,
                account.Name,
                account.Iban,
                Newest = account.ReportedBalances.OrderByDescending(balance => balance.Date).First(),
            })
            .ToListAsync(cancellationToken);
        return new
        {
            Accounts = accounts.Select(account => new
            {
                account.Id,
                account.Name,
                account.Iban,
                Balance = account.Newest.Amount,
                BalanceDate = account.Newest.Date,
            }),
            Total = accounts.Sum(account => account.Newest.Amount),
        };
    }

    private static async Task<IResult> CreateAsync(
        NewAccount input, ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        var name = input.Name?.Trim() ?? "";
        if ((CheckName(name) ?? CheckBalance(input.Balance, input.BalanceDate)) is { } problem)
        {
            return problem;
        }

        var account = new Account
        {
            UserId = user.GetId(),
            Name = name,
            Iban = string.IsNullOrWhiteSpace(input.Iban) ? null : input.Iban,
            ReportedBalances = { new ReportedBalance { Date = input.BalanceDate!.Value, Amount = input.Balance!.Value } },
        };
        if (account.Iban is not null && !IbanFormat().IsMatch(account.Iban))
        {
            return Results.Problem("Die IBAN ist ungültig.", statusCode: 400);
        }

        db.Accounts.Add(account);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Results.Problem("Es gibt schon ein Konto mit dieser IBAN.", statusCode: 409);
        }

        return Results.NoContent();
    }

    private static async Task<IResult> RenameAsync(
        int id, AccountName input, ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        var name = input.Name?.Trim() ?? "";
        if (CheckName(name) is { } problem)
        {
            return problem;
        }

        var userId = user.GetId();
        var renamed = await db.Accounts
            .Where(account => account.Id == id && account.UserId == userId)
            .ExecuteUpdateAsync(account => account.SetProperty(a => a.Name, name), cancellationToken);
        return renamed == 0 ? AccountNotFound() : Results.NoContent();
    }

    /// <summary>Adds a reported balance. A second one for the same date corrects the first.</summary>
    private static async Task<IResult> ReportBalanceAsync(
        int id, NewBalance input, ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        if (CheckBalance(input.Balance, input.BalanceDate) is { } problem)
        {
            return problem;
        }

        // One statement, so that simultaneous requests for the same date cannot collide.
        var saved = await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "ReportedBalances" ("AccountId", "Date", "Amount")
            SELECT "Id", {input.BalanceDate}, {input.Balance} FROM "Accounts" WHERE "Id" = {id} AND "UserId" = {user.GetId()}
            ON CONFLICT ("AccountId", "Date") DO UPDATE SET "Amount" = EXCLUDED."Amount"
            """,
            cancellationToken);
        return saved == 0 ? AccountNotFound() : Results.NoContent();
    }

    private static IResult AccountNotFound() => Results.Problem("Dieses Konto gibt es nicht.", statusCode: 404);

    private static IResult? CheckName(string name) => name.Length is 0 or > MaxNameLength
        ? Results.Problem($"Der Name muss 1 bis {MaxNameLength} Zeichen lang sein.", statusCode: 400)
        : null;

    private static IResult? CheckBalance(decimal? balance, DateOnly? date)
    {
        if (balance is not { } amount || Math.Abs(amount) > MaxBalance || amount != Math.Round(amount, 2))
        {
            return Results.Problem("Der Kontostand muss ein Betrag mit höchstens zwei Nachkommastellen sein.", statusCode: 400);
        }

        // A date in the future would stay the newest and hide later balances. The server runs in UTC, so the user's
        // day may already be one ahead.
        if (date is not { } day || day > DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1))
        {
            return Results.Problem("Der Kontostand braucht ein Datum, das nicht in der Zukunft liegt.", statusCode: 400);
        }

        return null;
    }

    [GeneratedRegex(@"^[A-Z]{2}[0-9]{2}[A-Z0-9]{11,30}\z")]
    private static partial Regex IbanFormat();
}
