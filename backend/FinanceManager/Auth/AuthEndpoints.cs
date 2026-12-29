using System.Security.Claims;
using FinanceManager.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace FinanceManager.Auth;

/// <summary>The endpoints for the setup, logging in and logging out.</summary>
public static class AuthEndpoints
{
    /// <summary>What the user enters to set up the app or to log in.</summary>
    /// <param name="Name">The name, which is trimmed.</param>
    /// <param name="Password">The password in plain text.</param>
    private record Credentials(string? Name, string? Password);

    /// <summary>Adds the endpoints, all of which work without a login.</summary>
    /// <param name="api">The routes to add them to.</param>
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

    /// <summary>Creates the first user with the starter categories and logs in.</summary>
    /// <param name="credentials">The user's name and password.</param>
    /// <param name="db">The database.</param>
    /// <param name="context">The request, whose answer starts the session.</param>
    /// <param name="cancellationToken">Cancels the setup when the client disconnects.</param>
    /// <returns>An empty answer, or a problem if the input is refused or there is a user already.</returns>
    private static async Task<IResult> SetUpAsync(
        Credentials credentials, AppDbContext db, HttpContext context, CancellationToken cancellationToken)
    {
        string name = credentials.Name?.Trim() ?? "";
        if (Names.Check(name) is { } problem)
        {
            return problem;
        }

        if (credentials.Password is not { Length: >= Passwords.MinLength } password)
        {
            return Results.Problem(
                $"Das Passwort muss mindestens {Passwords.MinLength} Zeichen lang sein.", statusCode: 400);
        }

        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // Makes simultaneous setups wait here, so that each one sees the user created before it.
        await db.Database.ExecuteSqlAsync($"""LOCK TABLE "Users" IN EXCLUSIVE MODE""", cancellationToken);
        if (await db.Users.AnyAsync(cancellationToken))
        {
            return Results.Problem("Die Einrichtung ist bereits abgeschlossen.", statusCode: 409);
        }

        var user = new User { Name = name, PasswordHash = Passwords.Hash(password) };
        db.Users.Add(user);
        await db.SaveChangesAsync(cancellationToken);
        db.Categories.AddRange(Category.Starters.Select(
            starter => new Category { UserId = user.Id, Name = starter.Name, Icon = starter.Icon }));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await context.StartSessionAsync(user);
        return Results.NoContent();
    }

    /// <summary>Logs in and starts a session.</summary>
    /// <param name="credentials">The user's name and password.</param>
    /// <param name="db">The database.</param>
    /// <param name="throttle">Limits the attempts after failed ones.</param>
    /// <param name="context">The request, whose answer starts the session.</param>
    /// <param name="cancellationToken">Cancels the query when the client disconnects.</param>
    /// <returns>
    /// An empty answer, or a problem if the credentials are wrong or there were too many failed attempts.
    /// </returns>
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

        string name = credentials.Name?.Trim() ?? "";
        User? user = await db.Users.SingleOrDefaultAsync(user => user.Name == name, cancellationToken);
        if (!Passwords.Verify(user, credentials.Password ?? ""))
        {
            return Results.Problem("Name oder Passwort ist falsch.", statusCode: 401);
        }

        throttle.Reset();
        await context.StartSessionAsync(user!);
        return Results.NoContent();
    }
}
