using System.Net;
using System.Net.Http.Json;
using FinanceManager.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FinanceManager.Tests;

/// <summary>Managing the categories themselves. Further users start without the admin's starter categories.</summary>
public class CategoryTests(AppFixture app, PostgresFixture postgres) : IClassFixture<AppFixture>
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    private record Category(int Id, string Name, int? ParentId, int TransactionCount);

    [Fact]
    public async Task New_admin_gets_starter_categories_that_do_not_come_back_after_deletion()
    {
        var client = await app.CreateLoggedInClientAsync();
        var starters = await ListAsync(client);
        Assert.InRange(starters.Length, 8, 12);
        Assert.Superset(
            new HashSet<string> { "Wohnen", "Lebensmittel", "Mobilität", "Gehalt" }, starters.Select(c => c.Name).ToHashSet());

        foreach (var category in starters)
        {
            await AssertStatusAsync(HttpStatusCode.NoContent, client.DeleteAsync($"/api/categories/{category.Id}", _cancellationToken));
        }

        Assert.Empty(await ListAsync(await app.CreateLoggedInClientAsync()));
    }

    [Fact]
    public async Task Migration_gives_an_existing_admin_starter_categories_once()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql($"{postgres.ConnectionString};Database=test_{Guid.NewGuid():N}").Options;
        await using var db = new AppDbContext(options);
        await db.GetService<IMigrator>().MigrateAsync("Transfers", _cancellationToken);
        await db.Database.ExecuteSqlAsync(
            $"""INSERT INTO "Users" ("Name", "PasswordHash", "SessionStamp") VALUES ('admin', '', {Guid.NewGuid()})""",
            _cancellationToken);

        await db.Database.MigrateAsync(_cancellationToken);
        Assert.Equal(
            Data.Category.StarterNames.Order(), (await db.Categories.Select(c => c.Name).ToListAsync(_cancellationToken)).Order());

        // What every start of the app does.
        await db.Categories.ExecuteDeleteAsync(_cancellationToken);
        await db.Database.MigrateAsync(_cancellationToken);
        Assert.False(await db.Categories.AnyAsync(_cancellationToken));
    }

    [Fact]
    public async Task Category_can_be_created_renamed_moved_and_deleted()
    {
        var client = await app.LogInAsNewUserAsync();
        var home = await CreateAsync(client, " Wohnen ");
        var car = await CreateAsync(client, "Auto");
        var fuel = await CreateAsync(client, "Tanken", home);
        Assert.Equal([(car, "Auto", null), (fuel, "Tanken", home), (home, "Wohnen", null)], await DescribeAsync(client));

        await AssertStatusAsync(HttpStatusCode.NoContent, PutAsync(client, fuel, "Benzin", car));
        Assert.Equal([(car, "Auto", null), (fuel, "Benzin", car), (home, "Wohnen", null)], await DescribeAsync(client));

        // Its subcategory moves to the top level.
        await AssertStatusAsync(HttpStatusCode.NoContent, client.DeleteAsync($"/api/categories/{car}", _cancellationToken));
        Assert.Equal([(fuel, "Benzin", null), (home, "Wohnen", null)], await DescribeAsync(client));

        await AssertStatusAsync(HttpStatusCode.BadRequest, PostAsync(client, " "));
        await AssertStatusAsync(HttpStatusCode.BadRequest, PutAsync(client, home, new string('x', 101)));
        await AssertStatusAsync(HttpStatusCode.NotFound, PutAsync(client, car, "Auto"));
        await AssertStatusAsync(HttpStatusCode.NotFound, client.DeleteAsync($"/api/categories/{car}", _cancellationToken));
    }

    [Fact]
    public async Task Third_level_is_refused()
    {
        var client = await app.LogInAsNewUserAsync();
        var top = await CreateAsync(client, "A");
        var sub = await CreateAsync(client, "B", top);
        var other = await CreateAsync(client, "C");
        var before = await DescribeAsync(client);

        await AssertStatusAsync(HttpStatusCode.BadRequest, PostAsync(client, "D", sub));
        await AssertStatusAsync(HttpStatusCode.BadRequest, PutAsync(client, other, "C", sub));
        // A category with subcategories cannot become one itself.
        await AssertStatusAsync(HttpStatusCode.BadRequest, PutAsync(client, top, "A", other));
        await AssertStatusAsync(HttpStatusCode.BadRequest, PutAsync(client, other, "C", other));

        Assert.Equal(before, await DescribeAsync(client));
    }

    [Fact]
    public async Task Simultaneous_moves_cannot_create_a_third_level()
    {
        var client = await app.LogInAsNewUserAsync();
        for (var i = 0; i < 10; i++)
        {
            var a = await CreateAsync(client, "A");
            var b = await CreateAsync(client, "B");
            var responses = await Task.WhenAll(
                PutAsync(client, a, "A", b), PutAsync(client, b, "B", a), PostAsync(client, "C", a), PostAsync(client, "D", b));
            Assert.All(responses, response => Assert.True((int)response.StatusCode < 500));
        }

        var parents = (await ListAsync(client)).ToDictionary(c => c.Id, c => c.ParentId);
        Assert.All(parents.Values.OfType<int>(), parent => Assert.Null(parents[parent]));
    }

    [Fact]
    public async Task Another_users_categories_are_out_of_reach()
    {
        var owner = await app.LogInAsNewUserAsync();
        var foreign = await CreateAsync(owner, "Privat");
        var client = await app.LogInAsNewUserAsync();
        var own = await CreateAsync(client, "Eigene");

        await AssertStatusAsync(HttpStatusCode.BadRequest, PostAsync(client, "Unter", foreign));
        await AssertStatusAsync(HttpStatusCode.BadRequest, PutAsync(client, own, "Eigene", foreign));
        await AssertStatusAsync(HttpStatusCode.NotFound, PutAsync(client, foreign, "Gekapert"));
        await AssertStatusAsync(HttpStatusCode.NotFound, client.DeleteAsync($"/api/categories/{foreign}", _cancellationToken));

        Assert.Equal([(own, "Eigene", null)], await DescribeAsync(client));
        Assert.Equal([(foreign, "Privat", null)], await DescribeAsync(owner));
    }

    private Task<HttpResponseMessage> PostAsync(HttpClient client, string name, int? parentId = null) =>
        client.PostAsJsonAsync("/api/categories", new { name, parentId }, _cancellationToken);

    private Task<HttpResponseMessage> PutAsync(HttpClient client, int id, string name, int? parentId = null) =>
        client.PutAsJsonAsync($"/api/categories/{id}", new { name, parentId }, _cancellationToken);

    private async Task<int> CreateAsync(HttpClient client, string name, int? parentId = null)
    {
        var known = (await ListAsync(client)).Select(c => c.Id).ToHashSet();
        await AssertStatusAsync(HttpStatusCode.NoContent, PostAsync(client, name, parentId));
        return (await ListAsync(client)).Single(c => !known.Contains(c.Id)).Id;
    }

    private async Task<Category[]> ListAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<Category[]>("/api/categories", _cancellationToken))!;

    private async Task<(int, string, int?)[]> DescribeAsync(HttpClient client) =>
        [.. (await ListAsync(client)).Select(c => (c.Id, c.Name, c.ParentId))];

    private static async Task AssertStatusAsync(HttpStatusCode expected, Task<HttpResponseMessage> response) =>
        Assert.Equal(expected, (await response).StatusCode);
}
