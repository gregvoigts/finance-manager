using System.Security.Claims;
using FinanceManager.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;

namespace FinanceManager.Auth;

public static class AuthEndpoints
{
    private const int MaxNameLength = 100;

    private record Credentials(string? Name, string? Password);

    public static void MapAuth(this IEndpointRouteBuilder api)
    {
        api.MapGet("/session", async (ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken) => new
        {
            SetupRequired = !await db.Users.AnyAsync(cancellationToken),
            UserName = user.Identity?.Name,
        }).AllowAnonymous();

        api.MapPost("/setup", SetUpAsync).AllowAnonymous();
        api.MapPost("/login", LogInAsync).AllowAnonymous();

        api.MapPost("/logout", async (HttpContext context) =>
        {
            await context.SignOutAsync();
            return Results.NoContent();
        }).AllowAnonymous();
    }

    private static async Task<IResult> SetUpAsync(
        Credentials credentials, AppDbContext db, HttpContext context, CancellationToken cancellationToken)
    {
        var name = credentials.Name?.Trim() ?? "";
        if (name.Length is 0 or > MaxNameLength)
        {
            return Results.Problem($"Der Name muss 1 bis {MaxNameLength} Zeichen lang sein.", statusCode: 400);
        }

        if (credentials.Password is not { Length: >= Passwords.MinLength } password)
        {
            return Results.Problem($"Das Passwort muss mindestens {Passwords.MinLength} Zeichen lang sein.", statusCode: 400);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // Makes simultaneous setups wait here, so that each one sees the user created before it.
        await db.Database.ExecuteSqlAsync($"""LOCK TABLE "Users" IN EXCLUSIVE MODE""", cancellationToken);
        if (await db.Users.AnyAsync(cancellationToken))
        {
            return Results.Problem("Die Einrichtung ist bereits abgeschlossen.", statusCode: 409);
        }

        var user = new User { Name = name, PasswordHash = Passwords.Hash(password) };
        db.Users.Add(user);
        await db.SaveChangesAsync(cancellationToken);
        db.Categories.AddRange(Category.StarterNames.Select(starter => new Category { UserId = user.Id, Name = starter }));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await context.StartSessionAsync(user);
        return Results.NoContent();
    }

    private static async Task<IResult> LogInAsync(
        Credentials credentials,
        AppDbContext db,
        LoginThrottle throttle,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var wait = (int)Math.Ceiling(throttle.BeginAttempt().TotalSeconds);
        if (wait > 0)
        {
            context.Response.Headers.RetryAfter = wait.ToString();
            return Results.Problem($"Zu viele Fehlversuche. Bitte in {wait} s erneut versuchen.", statusCode: 429);
        }

        var name = credentials.Name?.Trim() ?? "";
        var user = await db.Users.SingleOrDefaultAsync(user => user.Name == name, cancellationToken);
        if (!Passwords.Verify(user, credentials.Password ?? ""))
        {
            return Results.Problem("Name oder Passwort ist falsch.", statusCode: 401);
        }

        throttle.Reset();
        await context.StartSessionAsync(user!);
        return Results.NoContent();
    }
}
