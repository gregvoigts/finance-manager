using System.Net;
using System.Net.Http.Json;
using static FinanceManager.Tests.TestStatement;

namespace FinanceManager.Tests;

/// <summary>Assigning categories to transactions of the account "Giro" and filtering by them.</summary>
public class CategorizationTests(AppFixture app) : IClassFixture<AppFixture>
{
    private const string Savings = "DE75512108001245126199";

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    private record Category(int Id, string Name, int TransactionCount);

    private record Entry(int Id, string? TransferAccountName, string Purpose, bool Pending, int? CategoryId, string? CategorizedBy);

    private record EntryList(Entry[] Transactions, int Total);

    [Fact]
    public async Task User_sets_replaces_and_removes_a_category()
    {
        var client = await CreateGiroAsync();
        var (food, fun) = (await CreateCategoryAsync(client, "Lebensmittel"), await CreateCategoryAsync(client, "Freizeit"));
        await ImportAsync(client, Giro(Out("10.12.26", "Kino", "-9", "Film")));
        Assert.Equal((null, null), await DescribeAsync(client, "Film"));

        await CategorizeAsync(client, "Film", food);
        Assert.Equal((food, "User"), await DescribeAsync(client, "Film"));
        await CategorizeAsync(client, "Film", fun);
        Assert.Equal((fun, "User"), await DescribeAsync(client, "Film"));
        await CategorizeAsync(client, "Film", null);
        Assert.Equal((null, null), await DescribeAsync(client, "Film"));
    }

    [Fact]
    public async Task Category_is_kept_when_a_pending_transaction_is_booked()
    {
        var client = await CreateGiroAsync();
        var fun = await CreateCategoryAsync(client, "Freizeit");
        await ImportAsync(client, Giro(Out("10.12.26", "Kino", "-9", "angekündigt", "Vorgemerkt")));
        await CategorizeAsync(client, "angekündigt", fun);

        await ImportAsync(client, Giro(Out("12.12.26", "Kino", "-9", "gebucht")));

        Assert.False((await ListAsync(client)).Single().Pending);
        Assert.Equal((fun, "User"), await DescribeAsync(client, "gebucht"));
    }

    [Fact]
    public async Task Deleting_a_category_leaves_its_transactions_uncategorized()
    {
        var client = await CreateGiroAsync();
        var (food, fun) = (await CreateCategoryAsync(client, "Lebensmittel"), await CreateCategoryAsync(client, "Freizeit"));
        var cinema = await CreateCategoryAsync(client, "Kino", fun);
        await ImportAsync(client, Giro(
            Out("10.12.26", "A", "-1", "Brot"), Out("10.12.26", "B", "-2", "Zoo"), Out("10.12.26", "C", "-3", "Film")));
        await CategorizeAsync(client, "Brot", food);
        await CategorizeAsync(client, "Zoo", fun);
        await CategorizeAsync(client, "Film", cinema);
        var counts = (await ListCategoriesAsync(client)).ToDictionary(c => c.Id, c => c.TransactionCount);
        Assert.Equal((1, 1, 1), (counts[food], counts[fun], counts[cinema]));

        (await client.DeleteAsync($"/api/categories/{fun}", _cancellationToken)).EnsureSuccessStatusCode();

        Assert.Equal((null, null), await DescribeAsync(client, "Zoo"));
        Assert.Equal((food, "User"), await DescribeAsync(client, "Brot"));
        Assert.Equal((cinema, "User"), await DescribeAsync(client, "Film"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Transaction_loses_its_category_when_it_becomes_a_transfer(bool byImport)
    {
        var client = await CreateGiroAsync();
        var category = await CreateCategoryAsync(client, "Sparen");
        await ImportAsync(client, Giro(ToSavings("Rate"), Out("10.12.26", "Kino", "-9", "Film")));
        await CategorizeAsync(client, "Rate", category);
        await CategorizeAsync(client, "Film", category);

        await (byImport ? ImportAsync(client, CreateFor(Savings, "20.12.2026", "0")) : CreateAccountAsync(client, "Sparen", Savings));

        Assert.Equal((null, null), await DescribeAsync(client, "Rate"));
        Assert.Equal((category, "User"), await DescribeAsync(client, "Film"));

        var transfer = (await ListAsync(client)).Single(entry => entry.TransferAccountName is not null);
        Assert.Equal(HttpStatusCode.Conflict, (await PutCategoryAsync(client, transfer.Id, category)).StatusCode);
        Assert.Equal((null, null), await DescribeAsync(client, "Rate"));
    }

    [Fact]
    public async Task Transaction_categorized_while_it_becomes_a_transfer_has_no_category()
    {
        // Repeated, because the outcome depends on which request comes first.
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var client = await CreateGiroAsync();
            var category = await CreateCategoryAsync(client, "Sparen");
            await ImportAsync(client, Giro(ToSavings("Rate")));
            var id = (await ListAsync(client)).Single().Id;

            var categorize = PutCategoryAsync(client, id, category);
            await Task.WhenAll(categorize, ImportAsync(client, CreateFor(Savings, "20.12.2026", "0")));

            Assert.Contains((await categorize).StatusCode, new[] { HttpStatusCode.NoContent, HttpStatusCode.Conflict });
            var transfer = (await ListAsync(client)).Single();
            Assert.NotNull(transfer.TransferAccountName);
            Assert.Null(transfer.CategoryId);
            Assert.Null(transfer.CategorizedBy);
        }
    }

    [Fact]
    public async Task List_is_filtered_by_category_with_its_subcategories_and_by_uncategorized()
    {
        var client = await CreateGiroAsync();
        await CreateAccountAsync(client, "Sparen", Savings);
        var (food, fun) = (await CreateCategoryAsync(client, "Lebensmittel"), await CreateCategoryAsync(client, "Freizeit"));
        var cinema = await CreateCategoryAsync(client, "Kino", fun);
        await ImportAsync(client, Giro(
            Out("10.12.26", "A", "-1", "Brot"), Out("11.12.26", "B", "-2", "Zoo"), Out("12.12.26", "C", "-3", "Film"),
            Out("13.12.26", "D", "-4", "offen"), ToSavings("Rate")));
        await CategorizeAsync(client, "Brot", food);
        await CategorizeAsync(client, "Zoo", fun);
        await CategorizeAsync(client, "Film", cinema);

        Assert.Equal(["Film", "Zoo"], await PurposesAsync($"?categoryId={fun}"));
        Assert.Equal(["Film"], await PurposesAsync($"?categoryId={cinema}"));
        Assert.Equal(["Zoo"], await PurposesAsync($"?categoryId={fun}&search=zoo"));
        Assert.Equal(["offen"], await PurposesAsync("?uncategorized=true"));

        async Task<string[]> PurposesAsync(string query) => [.. (await ListAsync(client, query)).Select(entry => entry.Purpose)];
    }

    [Fact]
    public async Task Another_users_categories_and_transactions_are_out_of_reach()
    {
        var owner = await CreateGiroAsync();
        var foreignCategory = await CreateCategoryAsync(owner, "Privat");
        await ImportAsync(owner, Giro(Out("10.12.26", "Kino", "-9", "Film")));
        var foreignId = (await ListAsync(owner)).Single().Id;
        var client = await CreateGiroAsync();
        var ownCategory = await CreateCategoryAsync(client, "Eigene");
        await ImportAsync(client, Giro(Out("10.12.26", "Kino", "-9", "Film")));
        var ownId = (await ListAsync(client)).Single().Id;

        Assert.Equal(HttpStatusCode.BadRequest, (await PutCategoryAsync(client, ownId, foreignCategory)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PutCategoryAsync(client, foreignId, ownCategory)).StatusCode);

        Assert.Equal((null, null), await DescribeAsync(client, "Film"));
        Assert.Equal((null, null), await DescribeAsync(owner, "Film"));
    }

    private static string ToSavings(string purpose) =>
        Row("10.12.26", "Gebucht", "Erika Beispiel", "Erika Beispiel", purpose, "Ausgang", "-100", iban: Savings);

    private static byte[] Giro(params string[] rows) => Create("20.12.2026", "0", rows);

    private async Task<HttpClient> CreateGiroAsync()
    {
        var client = await app.LogInAsNewUserAsync();
        await CreateAccountAsync(client, "Giro", Iban);
        return client;
    }

    private async Task CreateAccountAsync(HttpClient client, string name, string iban) =>
        (await client.PostAsJsonAsync(
            "/api/accounts", new { Name = name, Iban = iban, Balance = 0, BalanceDate = "2026-01-01" }, _cancellationToken))
        .EnsureSuccessStatusCode();

    private async Task ImportAsync(HttpClient client, byte[] file)
    {
        using var form = new MultipartFormDataContent
        {
            { new ByteArrayContent(file), "file", "umsaetze.csv" },
            { new StringContent("Neu"), "accountName" },
        };
        (await client.PostAsync("/api/import", form, _cancellationToken)).EnsureSuccessStatusCode();
    }

    /// <summary>Names must be unique within a test.</summary>
    private async Task<int> CreateCategoryAsync(HttpClient client, string name, int? parentId = null)
    {
        (await client.PostAsJsonAsync("/api/categories", new { name, parentId }, _cancellationToken)).EnsureSuccessStatusCode();
        return (await ListCategoriesAsync(client)).Single(category => category.Name == name).Id;
    }

    private async Task<Category[]> ListCategoriesAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<Category[]>("/api/categories", _cancellationToken))!;

    private Task<HttpResponseMessage> PutCategoryAsync(HttpClient client, int id, int? categoryId) =>
        client.PutAsJsonAsync($"/api/transactions/{id}/category", new { categoryId }, _cancellationToken);

    private async Task CategorizeAsync(HttpClient client, string purpose, int? categoryId)
    {
        var id = (await ListAsync(client)).Single(entry => entry.Purpose == purpose).Id;
        (await PutCategoryAsync(client, id, categoryId)).EnsureSuccessStatusCode();
    }

    private async Task<(int?, string?)> DescribeAsync(HttpClient client, string purpose)
    {
        var entry = (await ListAsync(client)).Single(entry => entry.Purpose == purpose);
        return (entry.CategoryId, entry.CategorizedBy);
    }

    private async Task<Entry[]> ListAsync(HttpClient client, string query = "") =>
        (await client.GetFromJsonAsync<EntryList>($"/api/transactions{query}", _cancellationToken))!.Transactions;
}
