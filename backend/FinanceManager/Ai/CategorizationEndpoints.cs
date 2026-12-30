using System.Security.Claims;
using FinanceManager.Auth;
using FinanceManager.Data;
using Microsoft.EntityFrameworkCore;

namespace FinanceManager.Ai;

/// <summary>Lets each user start the AI categorization and follow its state.</summary>
public static class CategorizationEndpoints
{
    /// <summary>Adds the endpoints for the state and the start of the categorization.</summary>
    /// <param name="api">The routes that require a login.</param>
    public static void MapAiCategorization(this IEndpointRouteBuilder api)
    {
        api.MapGet("/ai-categorization", (ClaimsPrincipal user, CategorizationRunner runner) =>
        {
            (bool active, string? error, string? hint) = runner.GetStatus(user.GetId());
            return new { Active = active, Error = error, Hint = hint };
        });
        api.MapPost("/ai-categorization", StartAsync);
    }

    /// <summary>Starts a run for all uncategorized transactions, without waiting for it.</summary>
    /// <param name="user">The logged-in user, whose transactions to categorize.</param>
    /// <param name="db">The database.</param>
    /// <param name="runner">Runs the categorization.</param>
    /// <param name="cancellationToken">Cancels the request, but not a started run.</param>
    /// <returns>Status 204, or 400 with a German explanation without saved AI settings.</returns>
    private static async Task<IResult> StartAsync(
        ClaimsPrincipal user, AppDbContext db, CategorizationRunner runner, CancellationToken cancellationToken)
    {
        int userId = user.GetId();
        if (!await db.AiSettings.AnyAsync(settings => settings.UserId == userId, cancellationToken))
        {
            return Results.Problem("Trage zuerst unter KI-Einstellungen Adresse und Modell ein.", statusCode: 400);
        }

        runner.Start(userId);
        return Results.NoContent();
    }
}
