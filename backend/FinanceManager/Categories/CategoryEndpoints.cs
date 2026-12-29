using System.Security.Claims;
using System.Text.RegularExpressions;
using FinanceManager.Auth;
using FinanceManager.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace FinanceManager.Categories;

/// <summary>The endpoints for managing a user's categories.</summary>
public static partial class CategoryEndpoints
{
    private const int MaxIconLength = 50;

    /// <summary>What the user enters about a category.</summary>
    /// <param name="Name">The name, which is trimmed.</param>
    /// <param name="Icon">The name of the icon.</param>
    /// <param name="ParentId">The id of the parent, or null for the top level.</param>
    private record CategoryInput(string? Name, string? Icon, int? ParentId);

    /// <summary>Adds the endpoints.</summary>
    /// <param name="api">The group of the endpoints that need a login.</param>
    public static void MapCategories(this IEndpointRouteBuilder api)
    {
        api.MapGet("/categories", ListAsync);
        api.MapPost("/categories", CreateAsync);
        api.MapPut("/categories/{id:int}", UpdateAsync);
        api.MapDelete("/categories/{id:int}", DeleteAsync);
    }

    /// <summary>Returns the user's categories by name.</summary>
    /// <param name="user">The logged-in user.</param>
    /// <param name="db">The database.</param>
    /// <param name="cancellationToken">Cancels the query when the client disconnects.</param>
    /// <returns>All categories, each with the number of its own transactions.</returns>
    private static async Task<object> ListAsync(
        ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        int userId = user.GetId();
        return await db.Categories
            .Where(category => category.UserId == userId)
            .OrderBy(category => category.Name).ThenBy(category => category.Id)
            .Select(category => new
            {
                category.Id,
                category.Name,
                category.Icon,
                category.ParentId,
                // Without those of its subcategories.
                TransactionCount = db.Movements.Count(movement =>
                    movement.CategoryId == category.Id && movement.Sides.Any(side => side.Account.UserId == userId)),
            })
            .ToListAsync(cancellationToken);
    }

    /// <summary>Creates a category.</summary>
    /// <param name="input">The category's name, icon and parent.</param>
    /// <param name="user">The logged-in user, who owns the category.</param>
    /// <param name="db">The database.</param>
    /// <param name="cancellationToken">Cancels the queries when the client disconnects.</param>
    /// <returns>An empty answer, or a problem if the input is refused.</returns>
    private static async Task<IResult> CreateAsync(
        CategoryInput input, ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        var category = new Category { UserId = user.GetId(), Name = "", Icon = "" };
        db.Categories.Add(category);
        await using IDbContextTransaction transaction = await db.BeginExclusiveAsync(
            category.UserId, cancellationToken);
        if (await ApplyAsync(category, input, db, cancellationToken) is { } problem)
        {
            return problem;
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Results.NoContent();
    }

    /// <summary>Sets the name, icon and parent; without a parent, the category moves to the top level.</summary>
    /// <param name="id">The category's id.</param>
    /// <param name="input">The new name, icon and parent.</param>
    /// <param name="user">The logged-in user, who owns the category.</param>
    /// <param name="db">The database.</param>
    /// <param name="cancellationToken">Cancels the queries when the client disconnects.</param>
    /// <returns>An empty answer, or a problem if the input is refused or the user has no such category.</returns>
    private static async Task<IResult> UpdateAsync(
        int id, CategoryInput input, ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        int userId = user.GetId();
        await using IDbContextTransaction transaction = await db.BeginExclusiveAsync(
            userId, cancellationToken);
        Category? category = await db.Categories.SingleOrDefaultAsync(
            candidate => candidate.Id == id && candidate.UserId == userId, cancellationToken);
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

    /// <summary>
    /// Deletes a category. Its transactions become uncategorized and its subcategories move to the top level.
    /// </summary>
    /// <param name="id">The category's id.</param>
    /// <param name="user">The logged-in user, who owns the category.</param>
    /// <param name="db">The database.</param>
    /// <param name="cancellationToken">Cancels the queries when the client disconnects.</param>
    /// <returns>An empty answer, or a problem if the user has no such category.</returns>
    private static async Task<IResult> DeleteAsync(
        int id, ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        int userId = user.GetId();
        await using IDbContextTransaction transaction = await db.BeginExclusiveAsync(
            userId, cancellationToken);
        IQueryable<Category> category = db.Categories
            .Where(candidate => candidate.Id == id && candidate.UserId == userId);
        if (!await category.AnyAsync(cancellationToken))
        {
            return CategoryNotFound();
        }

        await db.Movements
            .Where(movement => movement.CategoryId == id && movement.Sides.Any(side => side.Account.UserId == userId))
            .ExecuteUpdateAsync(
                movement => movement
                    .SetProperty(changed => changed.CategoryId, (int?)null)
                    .SetProperty(changed => changed.CategorizedBy, (Categorizer?)null)
                    .SetProperty(changed => changed.Confidence, (int?)null),
                cancellationToken);
        await db.Categories
            .Where(child => child.ParentId == id && child.UserId == userId)
            .ExecuteUpdateAsync(
                child => child.SetProperty(changed => changed.ParentId, (int?)null), cancellationToken);
        await category.ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Results.NoContent();
    }

    /// <summary>
    /// Checks and sets the name, icon and parent. Call it within <see cref="AppDbContext.BeginExclusiveAsync"/>,
    /// because simultaneous moves could otherwise create a third level together.
    /// </summary>
    /// <param name="category">The category to change. It stays as it is if there is a problem.</param>
    /// <param name="input">The new name, icon and parent.</param>
    /// <param name="db">The database.</param>
    /// <param name="cancellationToken">Cancels the queries when the client disconnects.</param>
    /// <returns>The problem to answer with, or null if the input is valid.</returns>
    private static async Task<IResult?> ApplyAsync(
        Category category, CategoryInput input, AppDbContext db, CancellationToken cancellationToken)
    {
        string name = input.Name?.Trim() ?? "";
        if (Names.Check(name) is { } problem)
        {
            return problem;
        }

        if (string.IsNullOrEmpty(input.Icon))
        {
            return Results.Problem("Bitte wähle ein Symbol.", statusCode: 400);
        }

        if (input.Icon.Length > MaxIconLength || !IconName().IsMatch(input.Icon))
        {
            return Results.Problem("Dieses Symbol ist ungültig.", statusCode: 400);
        }

        if (input.ParentId is { } parentId)
        {
            bool parentIsTopLevel = await db.Categories.AnyAsync(
                parent => parent.Id == parentId && parent.UserId == category.UserId && parent.ParentId == null,
                cancellationToken);
            if (!parentIsTopLevel || parentId == category.Id)
            {
                return Results.Problem(
                    "Die übergeordnete Kategorie muss eine andere der obersten Ebene sein.", statusCode: 400);
            }

            if (await db.Categories.AnyAsync(
                child => child.ParentId == category.Id && child.UserId == category.UserId, cancellationToken))
            {
                return Results.Problem(
                    "Eine Kategorie mit Unterkategorien kann keiner anderen untergeordnet werden.", statusCode: 400);
            }
        }

        category.Name = name;
        category.Icon = input.Icon;
        category.ParentId = input.ParentId;
        return null;
    }

    /// <summary>Creates the answer for a category that does not exist or belongs to somebody else.</summary>
    /// <returns>The problem.</returns>
    private static IResult CategoryNotFound() => Results.Problem("Diese Kategorie gibt es nicht.", statusCode: 404);

    /// <summary>Matches what can be the name of an icon: lower-case words and numbers, joined by hyphens.</summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"\A[a-z0-9]+(-[a-z0-9]+)*\z")]
    private static partial Regex IconName();
}
