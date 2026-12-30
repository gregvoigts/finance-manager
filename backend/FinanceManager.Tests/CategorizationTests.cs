using System.Net;
using System.Net.Http.Json;
using static FinanceManager.Tests.TestApi;
using static FinanceManager.Tests.TestStatement;

namespace FinanceManager.Tests;

/// <summary>Assigning categories to transactions of the account "Giro" and filtering by them.</summary>
/// <param name="app">The app under test.</param>
public class CategorizationTests(AppFixture app) : IClassFixture<AppFixture>
{
    private const string Savings = "DE75512108001245126199";

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    /// <summary>A category as the category list returns it.</summary>
    /// <param name="Id">The category's number.</param>
    /// <param name="Name">The category's name.</param>
    /// <param name="TransactionCount">The number of transactions in the category.</param>
    private record Category(int Id, string Name, int TransactionCount);

    /// <summary>An entry of the transaction list, with the fields that these tests need.</summary>
    /// <param name="Id">The number of the entry.</param>
    /// <param name="TransferAccountName">
    /// The name of the other account of a transfer, or null for a transaction.
    /// </param>
    /// <param name="Purpose">The purpose text.</param>
    /// <param name="Pending">Whether the entry is pending.</param>
    /// <param name="CategoryId">The category, or null if there is none.</param>
    /// <param name="CategorizedBy">Who assigned the category, or null if there is none.</param>
    private record Entry(
        int Id, string? TransferAccountName, string Purpose, bool Pending, int? CategoryId, string? CategorizedBy);

    /// <summary>The answer of the transaction list.</summary>
    /// <param name="Transactions">The entries of the page.</param>
    /// <param name="Total">The number of all matching entries.</param>
    private record EntryList(Entry[] Transactions, int Total);

    /// <summary>
    /// A user can set, change and remove the category of a transaction, and each choice is recorded as the user's, so
    /// that the AI cannot overwrite it silently.
    /// </summary>
    [Fact]
    public async Task User_sets_replaces_and_removes_a_category()
    {
        HttpClient client = await CreateGiroAsync();
        (int food, int fun) =
            (await CreateCategoryAsync(client, "Lebensmittel"), await CreateCategoryAsync(client, "Freizeit"));
        await ImportAsync(client, Giro(Out("10.12.26", "Kino", "-9", "Film")));
        Assert.Equal((null, null), await DescribeAsync(client, "Film"));

        await CategorizeAsync(client, "Film", food);
        Assert.Equal((food, "User"), await DescribeAsync(client, "Film"));
        await CategorizeAsync(client, "Film", fun);
        Assert.Equal((fun, "User"), await DescribeAsync(client, "Film"));
        await CategorizeAsync(client, "Film", null);
        Assert.Equal((null, null), await DescribeAsync(client, "Film"));
    }

    /// <summary>
    /// A category survives the booking of a pending transaction, so that the user does not have to categorize it again.
    /// </summary>
    [Fact]
    public async Task Category_is_kept_when_a_pending_transaction_is_booked()
    {
        HttpClient client = await CreateGiroAsync();
        int fun = await CreateCategoryAsync(client, "Freizeit");
        await ImportAsync(client, Giro(Out("10.12.26", "Kino", "-9", "angekündigt", "Vorgemerkt")));
        await CategorizeAsync(client, "angekündigt", fun);

        await ImportAsync(client, Giro(Out("12.12.26", "Kino", "-9", "gebucht")));

        Assert.False((await ListAsync(client)).Single().Pending);
        Assert.Equal((fun, "User"), await DescribeAsync(client, "gebucht"));
    }

    /// <summary>
    /// Deleting a category uncategorizes its transactions and leaves those of other categories alone, so that no
    /// transaction keeps a category that no longer exists.
    /// </summary>
    [Fact]
    public async Task Deleting_a_category_leaves_its_transactions_uncategorized()
    {
        HttpClient client = await CreateGiroAsync();
        (int food, int fun) =
            (await CreateCategoryAsync(client, "Lebensmittel"), await CreateCategoryAsync(client, "Freizeit"));
        int cinema = await CreateCategoryAsync(client, "Kino", fun);
        await ImportAsync(client, Giro(
            Out("10.12.26", "A", "-1", "Brot"), Out("10.12.26", "B", "-2", "Zoo"), Out("10.12.26", "C", "-3", "Film")));
        await CategorizeAsync(client, "Brot", food);
        await CategorizeAsync(client, "Zoo", fun);
        await CategorizeAsync(client, "Film", cinema);
        Dictionary<int, int> counts =
            (await ListCategoriesAsync(client)).ToDictionary(c => c.Id, c => c.TransactionCount);
        Assert.Equal((1, 1, 1), (counts[food], counts[fun], counts[cinema]));

        (await client.DeleteAsync($"/api/categories/{fun}", _cancellationToken)).EnsureSuccessStatusCode();

        Assert.Equal((null, null), await DescribeAsync(client, "Zoo"));
        Assert.Equal((food, "User"), await DescribeAsync(client, "Brot"));
        Assert.Equal((cinema, "User"), await DescribeAsync(client, "Film"));
    }

    /// <summary>
    /// A transaction loses its category when it becomes a transfer, whether the other account is added before or after
    /// the import, because a transfer has no category.
    /// </summary>
    /// <param name="byImport">Whether the other account arrives with an import, or is created directly.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Transaction_loses_its_category_when_it_becomes_a_transfer(bool byImport)
    {
        HttpClient client = await CreateGiroAsync();
        int category = await CreateCategoryAsync(client, "Sparen");
        await ImportAsync(client, Giro(ToSavings("Rate"), Out("10.12.26", "Kino", "-9", "Film")));
        await CategorizeAsync(client, "Rate", category);
        await CategorizeAsync(client, "Film", category);

        await (byImport
            ? ImportAsync(client, CreateFor(Savings, "20.12.2026", "0"), "Neu")
            : CreateAccountAsync(client, "Sparen", Savings));

        Assert.Equal((null, null), await DescribeAsync(client, "Rate"));
        Assert.Equal((category, "User"), await DescribeAsync(client, "Film"));

        Entry transfer = (await ListAsync(client)).Single(entry => entry.TransferAccountName is not null);
        Assert.Equal(HttpStatusCode.Conflict, (await PutCategoryAsync(client, transfer.Id, category)).StatusCode);
        Assert.Equal((null, null), await DescribeAsync(client, "Rate"));
    }

    /// <summary>
    /// A transaction that is categorized while it becomes a transfer ends up without a category, because a transfer
    /// must not have one, whichever request comes first.
    /// </summary>
    [Fact]
    public async Task Transaction_categorized_while_it_becomes_a_transfer_has_no_category()
    {
        // Repeated, because the outcome depends on which request comes first.
        for (int attempt = 0; attempt < 20; attempt++)
        {
            HttpClient client = await CreateGiroAsync();
            int category = await CreateCategoryAsync(client, "Sparen");
            await ImportAsync(client, Giro(ToSavings("Rate")));
            int id = (await ListAsync(client)).Single().Id;

            Task<HttpResponseMessage> categorize = PutCategoryAsync(client, id, category);
            await Task.WhenAll(categorize, ImportAsync(client, CreateFor(Savings, "20.12.2026", "0"), "Neu"));

            Assert.Contains((await categorize).StatusCode, new[] { HttpStatusCode.NoContent, HttpStatusCode.Conflict });
            Entry transfer = (await ListAsync(client)).Single();
            Assert.NotNull(transfer.TransferAccountName);
            Assert.Null(transfer.CategoryId);
            Assert.Null(transfer.CategorizedBy);
        }
    }

    /// <summary>Checks the category filter for a parent with and without its subcategories, and for none.</summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task List_is_filtered_by_category_with_its_subcategories_and_by_uncategorized()
    {
        HttpClient client = await CreateGiroAsync();
        await CreateAccountAsync(client, "Sparen", Savings);
        int food = await CreateCategoryAsync(client, "Lebensmittel");
        int fun = await CreateCategoryAsync(client, "Freizeit");
        int cinema = await CreateCategoryAsync(client, "Kino", fun);
        await ImportAsync(client, Giro(
            Out("10.12.26", "A", "-1", "Brot"), Out("11.12.26", "B", "-2", "Zoo"), Out("12.12.26", "C", "-3", "Film"),
            Out("13.12.26", "D", "-4", "offen"), ToSavings("Rate")));
        await CategorizeAsync(client, "Brot", food);
        await CategorizeAsync(client, "Zoo", fun);
        await CategorizeAsync(client, "Film", cinema);

        Assert.Equal(["Film", "Zoo"], await PurposesAsync($"?categoryId={fun}"));
        Assert.Equal(["Film"], await PurposesAsync($"?categoryId={cinema}"));
        Assert.Equal(["Zoo"], await PurposesAsync($"?categoryId={fun}&search=zoo"));
        Assert.Equal(["Zoo"], await PurposesAsync($"?categoryId={fun}&withoutSubcategories=true"));
        Assert.Equal(["offen"], await PurposesAsync("?uncategorized=true"));

        // Lists the purposes of the entries that match the query string, in the order of the list.
        async Task<string[]> PurposesAsync(string query) =>
            [.. (await ListAsync(client, query)).Select(entry => entry.Purpose)];
    }

    /// <summary>
    /// Categories and transactions of another user are out of reach: they cannot be assigned and stay hidden, so that
    /// users never see or change each other's data.
    /// </summary>
    [Fact]
    public async Task Another_users_categories_and_transactions_are_out_of_reach()
    {
        HttpClient owner = await CreateGiroAsync();
        int foreignCategory = await CreateCategoryAsync(owner, "Privat");
        await ImportAsync(owner, Giro(Out("10.12.26", "Kino", "-9", "Film")));
        int foreignId = (await ListAsync(owner)).Single().Id;
        HttpClient client = await CreateGiroAsync();
        int ownCategory = await CreateCategoryAsync(client, "Eigene");
        await ImportAsync(client, Giro(Out("10.12.26", "Kino", "-9", "Film")));
        int ownId = (await ListAsync(client)).Single().Id;

        Assert.Equal(HttpStatusCode.BadRequest, (await PutCategoryAsync(client, ownId, foreignCategory)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PutCategoryAsync(client, foreignId, ownCategory)).StatusCode);

        Assert.Equal((null, null), await DescribeAsync(client, "Film"));
        Assert.Equal((null, null), await DescribeAsync(owner, "Film"));
    }

    /// <summary>Returns a row that moves 100 euros from the Giro account to the Sparen account.</summary>
    /// <param name="purpose">The purpose text of the row.</param>
    /// <returns>The row in the bank's CSV format.</returns>
    private static string ToSavings(string purpose) =>
        Row("10.12.26", "Gebucht", "Erika Beispiel", "Erika Beispiel", purpose, "Ausgang", "-100", iban: Savings);

    /// <summary>Creates a statement of the Giro account, with a balance of zero on 20 December 2026.</summary>
    /// <param name="rows">The rows of the statement.</param>
    /// <returns>The statement as the bank's CSV file.</returns>
    private static byte[] Giro(params string[] rows) => Create("20.12.2026", "0", rows);

    /// <summary>Logs in a new user and creates their Giro account with the test IBAN.</summary>
    /// <returns>The client of the new user.</returns>
    private async Task<HttpClient> CreateGiroAsync()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await CreateAccountAsync(client, "Giro", Iban);
        return client;
    }

    /// <summary>Returns the categories of the client's user.</summary>
    /// <param name="client">The client of the user.</param>
    /// <returns>The categories.</returns>
    private async Task<Category[]> ListCategoriesAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<Category[]>("/api/categories", _cancellationToken))!;

    /// <summary>Returns the category and the assigner of the transaction with the given purpose.</summary>
    /// <param name="client">The client of the user.</param>
    /// <param name="purpose">The purpose text of the transaction.</param>
    /// <returns>The category id and who assigned it, or nulls if it has none.</returns>
    private async Task<(int?, string?)> DescribeAsync(HttpClient client, string purpose)
    {
        Entry entry = (await ListAsync(client)).Single(entry => entry.Purpose == purpose);
        return (entry.CategoryId, entry.CategorizedBy);
    }

    /// <summary>Returns the transactions of the client's user that match the query string.</summary>
    /// <param name="client">The client of the user.</param>
    /// <param name="query">The filter as a query string, which may be empty.</param>
    /// <returns>The entries of the list.</returns>
    private async Task<Entry[]> ListAsync(HttpClient client, string query = "") =>
        (await client.GetFromJsonAsync<EntryList>($"/api/transactions{query}", _cancellationToken))!.Transactions;
}
