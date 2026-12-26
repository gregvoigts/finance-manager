using FinanceManager.Data;
using Microsoft.EntityFrameworkCore;

namespace FinanceManager.Health;

public static class HealthEndpoints
{
    public static void MapHealth(this IEndpointRouteBuilder api)
    {
        api.MapGet("/health", async (AppDbContext db, CancellationToken cancellationToken) =>
            (await db.Database.GetPendingMigrationsAsync(cancellationToken)).Any()
                ? Results.StatusCode(StatusCodes.Status503ServiceUnavailable)
                : Results.Ok()).AllowAnonymous();
    }
}
