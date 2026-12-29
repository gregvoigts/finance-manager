using System.Net;
using System.Net.Http.Json;
using FinanceManager.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using static FinanceManager.Tests.TestApi;

namespace FinanceManager.Tests;

/// <summary>Managing the categories themselves. Further users start without the admin's starter categories.</summary>
/// <param name="app">The app with its own database.</param>
/// <param name="postgres">The database server, for a test of the migrations.</param>
public class CategoryTests(AppFixture app, PostgresFixture postgres) : IClassFixture<AppFixture>
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    /// <summary>A category in the list.</summary>
    /// <param name="Id">The category's id.</param>
    /// <param name="Name">The category's name.</param>
    /// <param name="Icon">The name of the category's icon.</param>
    /// <param name="ParentId">The parent's id, or null at the top level.</param>
    private record Category(int Id, string Name, string Icon, int? ParentId);

    /// <summary>The starter categories with their icons, by name.</summary>
    private static readonly (string Name, string Icon)[] s_starters =
    [
        ("Einkäufe", "shopping-bag"), ("Freizeit", "ticket"), ("Gehalt", "cash"), ("Gesundheit", "heartbeat"),
        ("Lebensmittel", "shopping-cart"), ("Mobilität", "car"), ("Reisen", "plane"),
        ("Restaurants", "tools-kitchen-2"), ("Versicherungen", "shield-check"), ("Wohnen", "home"),
    ];

    /// <summary>Checks the starter categories of the first user, and that they are not created again.</summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task New_admin_gets_starter_categories_that_do_not_come_back_after_deletion()
    {
        HttpClient client = await app.CreateLoggedInClientAsync();
        Category[] starters = await ListAsync(client);
        Assert.Equal(s_starters, starters.Select(category => (category.Name, category.Icon)).Order());

        foreach (Category category in starters)
        {
            await AssertStatusAsync(
                HttpStatusCode.NoContent, client.DeleteAsync($"/api/categories/{category.Id}", _cancellationToken));
        }

        Assert.Empty(await ListAsync(await app.CreateLoggedInClientAsync()));
    }

    /// <summary>
    /// Checks what the migrations give a user from before the categories, and that starting the app again adds nothing.
    /// </summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Migration_gives_an_existing_admin_starter_categories_once()
    {
        DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql($"{postgres.ConnectionString};Database=test_{Guid.NewGuid():N}").Options;
        await using var db = new AppDbContext(options);
        await db.GetService<IMigrator>().MigrateAsync("Transfers", _cancellationToken);
        await db.Database.ExecuteSqlAsync(
            $"""INSERT INTO "Users" ("Name", "PasswordHash", "SessionStamp") VALUES ('admin', '', {Guid.NewGuid()})""",
            _cancellationToken);

        await db.Database.MigrateAsync(_cancellationToken);
        List<Data.Category> starters = await db.Categories.ToListAsync(_cancellationToken);
        Assert.Equal(s_starters, starters.Select(category => (category.Name, category.Icon)).Order());

        // What every start of the app does.
        await db.Categories.ExecuteDeleteAsync(_cancellationToken);
        await db.Database.MigrateAsync(_cancellationToken);
        Assert.False(await db.Categories.AnyAsync(_cancellationToken));
    }

    /// <summary>Checks the life of a category, and that unusable names and unknown categories are refused.</summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Category_can_be_created_renamed_moved_and_deleted()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        int home = await CreateCategoryAsync(client, " Wohnen ");
        int car = await CreateCategoryAsync(client, "Auto");
        int fuel = await CreateCategoryAsync(client, "Tanken", home);
        Assert.Equal(
            [(car, "Auto", null), (fuel, "Tanken", home), (home, "Wohnen", null)], await DescribeAsync(client));

        await AssertStatusAsync(HttpStatusCode.NoContent, PutAsync(client, fuel, "Benzin", car));
        Assert.Equal(
            [(car, "Auto", null), (fuel, "Benzin", car), (home, "Wohnen", null)], await DescribeAsync(client));

        // Its subcategory moves to the top level.
        await AssertStatusAsync(
            HttpStatusCode.NoContent, client.DeleteAsync($"/api/categories/{car}", _cancellationToken));
        Assert.Equal([(fuel, "Benzin", null), (home, "Wohnen", null)], await DescribeAsync(client));

        await AssertStatusAsync(HttpStatusCode.BadRequest, PostAsync(client, " "));
        await AssertStatusAsync(HttpStatusCode.BadRequest, PutAsync(client, home, new string('x', 101)));
        await AssertStatusAsync(HttpStatusCode.NotFound, PutAsync(client, car, "Auto"));
        await AssertStatusAsync(
            HttpStatusCode.NotFound, client.DeleteAsync($"/api/categories/{car}", _cancellationToken));
    }

    /// <summary>Checks that an icon is saved, changed and returned, also for subcategories and several times.</summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Icon_is_saved_changed_and_returned()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        int home = await CreateCategoryAsync(client, "Wohnen", icon: "home");
        await CreateCategoryAsync(client, "Miete", home, "tools-kitchen-2");
        await CreateCategoryAsync(client, "Zweitwohnung", icon: "home");
        Assert.Equal(["tools-kitchen-2", "home", "home"], (await ListAsync(client)).Select(category => category.Icon));

        await AssertStatusAsync(HttpStatusCode.NoContent, PutAsync(client, home, "Wohnen", icon: "key"));
        Assert.Equal(["tools-kitchen-2", "key", "home"], (await ListAsync(client)).Select(category => category.Icon));
    }

    /// <summary>Checks that a category can neither be created with an unusable icon nor changed to it.</summary>
    /// <param name="icon">The name of the icon, or null for none.</param>
    /// <param name="message">What the user reads.</param>
    /// <returns>A task that ends with the test.</returns>
    [Theory]
    [InlineData(null, "Bitte wähle ein Symbol.")]
    [InlineData("", "Bitte wähle ein Symbol.")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "Dieses Symbol ist ungültig.")]
    [InlineData("Home", "Dieses Symbol ist ungültig.")]
    [InlineData("shopping cart", "Dieses Symbol ist ungültig.")]
    [InlineData("home-", "Dieses Symbol ist ungültig.")]
    [InlineData("home\n", "Dieses Symbol ist ungültig.")]
    [InlineData("<svg>", "Dieses Symbol ist ungültig.")]
    public async Task Missing_or_malformed_icon_is_refused(string? icon, string message)
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        int home = await CreateCategoryAsync(client, "Wohnen", icon: "home");

        foreach (HttpResponseMessage response in new[]
        {
            await PostAsync(client, "Auto", icon: icon), await PutAsync(client, home, "Haus", icon: icon),
        })
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains(message, await response.Content.ReadAsStringAsync(_cancellationToken));
        }

        Category unchanged = Assert.Single(await ListAsync(client));
        Assert.Equal(("Wohnen", "home"), (unchanged.Name, unchanged.Icon));
    }

    /// <summary>Checks that no change can put a category below a subcategory or below itself.</summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Third_level_is_refused()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        int top = await CreateCategoryAsync(client, "A");
        int sub = await CreateCategoryAsync(client, "B", top);
        int other = await CreateCategoryAsync(client, "C");
        (int, string, int?)[] before = await DescribeAsync(client);

        await AssertStatusAsync(HttpStatusCode.BadRequest, PostAsync(client, "D", sub));
        await AssertStatusAsync(HttpStatusCode.BadRequest, PutAsync(client, other, "C", sub));
        // A category with subcategories cannot become one itself.
        await AssertStatusAsync(HttpStatusCode.BadRequest, PutAsync(client, top, "A", other));
        await AssertStatusAsync(HttpStatusCode.BadRequest, PutAsync(client, other, "C", other));

        Assert.Equal(before, await DescribeAsync(client));
    }

    /// <summary>
    /// Checks that moves at the same time neither fail unexpectedly nor create a third level together.
    /// </summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Simultaneous_moves_cannot_create_a_third_level()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        for (int i = 0; i < 10; i++)
        {
            int first = await CreateCategoryAsync(client, "A");
            int second = await CreateCategoryAsync(client, "B");
            HttpResponseMessage[] responses = await Task.WhenAll(
                PutAsync(client, first, "A", second),
                PutAsync(client, second, "B", first),
                PostAsync(client, "C", first),
                PostAsync(client, "D", second));
            Assert.All(responses, response => Assert.True((int)response.StatusCode < 500));
        }

        Dictionary<int, int?> parents = (await ListAsync(client))
            .ToDictionary(category => category.Id, category => category.ParentId);
        Assert.All(parents.Values.OfType<int>(), parent => Assert.Null(parents[parent]));
    }

    /// <summary>Checks that a user can neither use, change nor delete another user's category.</summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Another_users_categories_are_out_of_reach()
    {
        HttpClient owner = await app.LogInAsNewUserAsync();
        int foreign = await CreateCategoryAsync(owner, "Privat");
        HttpClient client = await app.LogInAsNewUserAsync();
        int own = await CreateCategoryAsync(client, "Eigene");

        await AssertStatusAsync(HttpStatusCode.BadRequest, PostAsync(client, "Unter", foreign));
        await AssertStatusAsync(HttpStatusCode.BadRequest, PutAsync(client, own, "Eigene", foreign));
        await AssertStatusAsync(HttpStatusCode.NotFound, PutAsync(client, foreign, "Gekapert"));
        await AssertStatusAsync(
            HttpStatusCode.NotFound, client.DeleteAsync($"/api/categories/{foreign}", _cancellationToken));

        Assert.Equal([(own, "Eigene", null)], await DescribeAsync(client));
        Assert.Equal([(foreign, "Privat", null)], await DescribeAsync(owner));
    }

    /// <summary>Asks to create a category.</summary>
    /// <param name="client">The user's client.</param>
    /// <param name="name">The name.</param>
    /// <param name="parentId">The id of the parent, or null for the top level.</param>
    /// <param name="icon">The name of the icon.</param>
    /// <returns>The answer, which can be a refusal.</returns>
    private Task<HttpResponseMessage> PostAsync(
        HttpClient client, string name, int? parentId = null, string? icon = "tag") =>
        client.PostAsJsonAsync("/api/categories", new { name, parentId, icon }, _cancellationToken);

    /// <summary>Asks to change a category.</summary>
    /// <param name="client">The user's client.</param>
    /// <param name="id">The category's id.</param>
    /// <param name="name">The new name.</param>
    /// <param name="parentId">The id of the new parent, or null for the top level.</param>
    /// <param name="icon">The name of the new icon.</param>
    /// <returns>The answer, which can be a refusal.</returns>
    private Task<HttpResponseMessage> PutAsync(
        HttpClient client, int id, string name, int? parentId = null, string? icon = "tag") =>
        client.PutAsJsonAsync($"/api/categories/{id}", new { name, parentId, icon }, _cancellationToken);

    /// <summary>Lists the categories.</summary>
    /// <param name="client">The user's client.</param>
    /// <returns>The categories in the order of the app.</returns>
    private async Task<Category[]> ListAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<Category[]>("/api/categories", _cancellationToken))!;

    /// <summary>Lists what the tests of names and levels compare.</summary>
    /// <param name="client">The user's client.</param>
    /// <returns>The id, name and parent of each category in the order of the app.</returns>
    private async Task<(int, string, int?)[]> DescribeAsync(HttpClient client) =>
        [.. (await ListAsync(client)).Select(category => (category.Id, category.Name, category.ParentId))];

    /// <summary>Checks the status of an answer.</summary>
    /// <param name="expected">The expected status.</param>
    /// <param name="response">The request, which may still be running.</param>
    /// <returns>A task that ends with the check.</returns>
    private static async Task AssertStatusAsync(HttpStatusCode expected, Task<HttpResponseMessage> response) =>
        Assert.Equal(expected, (await response).StatusCode);
}
