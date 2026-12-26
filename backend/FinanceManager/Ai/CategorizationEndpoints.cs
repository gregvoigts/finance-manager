using System.Security.Claims;
using FinanceManager.Auth;
using FinanceManager.Data;
using Microsoft.EntityFrameworkCore;

namespace FinanceManager.Ai;

public static class CategorizationEndpoints
{
    public static void MapAiCategorization(this IEndpointRouteBuilder api)
    {
        api.MapGet("/ai-categorization", (ClaimsPrincipal user, CategorizationRunner runner) =>
        {
            var (active, error) = runner.GetStatus(user.GetId());
            return new { Active = active, Error = error };
        });
        api.MapPost("/ai-categorization", StartAsync);
    }

    /// <summary>Starts a run for all uncategorized transactions, without waiting for it.</summary>
    private static async Task<IResult> StartAsync(
        ClaimsPrincipal user, AppDbContext db, CategorizationRunner runner, CancellationToken cancellationToken)
    {
        var userId = user.GetId();
        if (!await db.AiSettings.AnyAsync(settings => settings.UserId == userId, cancellationToken))
        {
            return Results.Problem("Trage zuerst unter KI-Einstellungen Adresse und Modell ein.", statusCode: 400);
        }

        runner.Start(userId);
        return Results.NoContent();
    }
}
