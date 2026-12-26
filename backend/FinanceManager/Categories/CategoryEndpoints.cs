using System.Security.Claims;
using FinanceManager.Auth;
using FinanceManager.Data;
using Microsoft.EntityFrameworkCore;

namespace FinanceManager.Categories;

public static class CategoryEndpoints
{
    private record CategoryInput(string? Name, int? ParentId);

    public static void MapCategories(this IEndpointRouteBuilder api)
    {
        api.MapGet("/categories", ListAsync);
        api.MapPost("/categories", CreateAsync);
        api.MapPut("/categories/{id:int}", UpdateAsync);
        api.MapDelete("/categories/{id:int}", DeleteAsync);
    }

    private static async Task<object> ListAsync(ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        var userId = user.GetId();
        return await db.Categories
            .Where(category => category.UserId == userId)
            .OrderBy(category => category.Name).ThenBy(category => category.Id)
            .Select(category => new
            {
                category.Id,
                category.Name,
                category.ParentId,
                // Without those of its subcategories.
                TransactionCount = db.Movements.Count(movement =>
                    movement.CategoryId == category.Id && movement.Sides.Any(side => side.Account.UserId == userId)),
            })
            .ToListAsync(cancellationToken);
    }

    private static async Task<IResult> CreateAsync(
        CategoryInput input, ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        var category = new Category { UserId = user.GetId(), Name = "" };
        db.Categories.Add(category);
        await using var transaction = await db.BeginExclusiveAsync(category.UserId, cancellationToken);
        if (await ApplyAsync(category, input, db, cancellationToken) is { } problem)
        {
            return problem;
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Results.NoContent();
    }

    /// <summary>Sets both the name and the parent; without a parent, the category moves to the top level.</summary>
    private static async Task<IResult> UpdateAsync(
        int id, CategoryInput input, ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        var userId = user.GetId();
        await using var transaction = await db.BeginExclusiveAsync(userId, cancellationToken);
        var category = await db.Categories.SingleOrDefaultAsync(c => c.Id == id && c.UserId == userId, cancellationToken);
        if (category is null)
        {
            return CategoryNotFound();
        }

        if (await ApplyAsync(category, input, db, cancellationToken) is { } problem)
        {
            return problem;
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Results.NoContent();
    }

    /// <summary>Its transactions become uncategorized and its subcategories move to the top level.</summary>
    private static async Task<IResult> DeleteAsync(
        int id, ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        var userId = user.GetId();
        await using var transaction = await db.BeginExclusiveAsync(userId, cancellationToken);
        var category = db.Categories.Where(c => c.Id == id && c.UserId == userId);
        if (!await category.AnyAsync(cancellationToken))
        {
            return CategoryNotFound();
        }

        await db.Movements
            .Where(movement => movement.CategoryId == id && movement.Sides.Any(side => side.Account.UserId == userId))
            .ExecuteUpdateAsync(
                movement => movement
                    .SetProperty(m => m.CategoryId, (int?)null)
                    .SetProperty(m => m.CategorizedBy, (Categorizer?)null)
                    .SetProperty(m => m.Confidence, (int?)null),
                cancellationToken);
        await db.Categories
            .Where(c => c.ParentId == id && c.UserId == userId)
            .ExecuteUpdateAsync(c => c.SetProperty(sub => sub.ParentId, (int?)null), cancellationToken);
        await category.ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Results.NoContent();
    }

    /// <summary>
    /// Checks and sets the name and parent. Call it within <see cref="AppDbContext.BeginExclusiveAsync"/>, because
    /// simultaneous moves could otherwise create a third level together.
    /// </summary>
    private static async Task<IResult?> ApplyAsync(
        Category category, CategoryInput input, AppDbContext db, CancellationToken cancellationToken)
    {
        var name = input.Name?.Trim() ?? "";
        if (Names.Check(name) is { } problem)
        {
            return problem;
        }

        if (input.ParentId is { } parentId)
        {
            var parentIsTopLevel = await db.Categories.AnyAsync(
                c => c.Id == parentId && c.UserId == category.UserId && c.ParentId == null, cancellationToken);
            if (!parentIsTopLevel || parentId == category.Id)
            {
                return Results.Problem("Die übergeordnete Kategorie muss eine andere der obersten Ebene sein.", statusCode: 400);
            }

            if (await db.Categories.AnyAsync(c => c.ParentId == category.Id && c.UserId == category.UserId, cancellationToken))
            {
                return Results.Problem(
                    "Eine Kategorie mit Unterkategorien kann keiner anderen untergeordnet werden.", statusCode: 400);
            }
        }

        category.Name = name;
        category.ParentId = input.ParentId;
        return null;
    }

    private static IResult CategoryNotFound() => Results.Problem("Diese Kategorie gibt es nicht.", statusCode: 404);
}
