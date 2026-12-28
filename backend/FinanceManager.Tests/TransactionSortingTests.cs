using System.Net;
using System.Net.Http.Json;
using static FinanceManager.Tests.TestApi;
using static FinanceManager.Tests.TestStatement;

namespace FinanceManager.Tests;

/// <summary>The order of the transaction list.</summary>
/// <param name="app">The app under test.</param>
public class TransactionSortingTests(AppFixture app) : IClassFixture<AppFixture>
{
    private const string Savings = "DE75512108001245126199";

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    /// <summary>An account of the overview.</summary>
    /// <param name="Id">The account's number.</param>
    /// <param name="Name">The account's name.</param>
    private record Account(int Id, string Name);

    /// <summary>The overview.</summary>
    /// <param name="Accounts">The user's accounts.</param>
    private record Overview(Account[] Accounts);

    /// <summary>An entry of the transaction list.</summary>
    /// <param name="Purpose">The purpose, unique within the test data.</param>
    private record Entry(string Purpose);

    /// <summary>The transaction list.</summary>
    /// <param name="Transactions">The matching entries in the requested order.</param>
    private record EntryList(Entry[] Transactions);

    /// <summary>
    /// Checks the order of the whole list, and that every shorter page holds the first entries of the same order.
    /// </summary>
    /// <param name="query">The order and filters. "giro" stands for the id of that account.</param>
    /// <param name="purposes">The purposes expected, separated by spaces.</param>
    /// <returns>A task that ends with the test.</returns>
    [Theory]
    [InlineData("", "Rück Zinsen Obst Rate Lohn Butter Käse Brot Eintritt")]
    [InlineData("sort=date", "Rück Zinsen Obst Rate Lohn Butter Käse Brot Eintritt")]
    [InlineData("sort=date&ascending=true", "Eintritt Brot Butter Käse Lohn Rate Obst Zinsen Rück")]
    // As in a German dictionary: neither case nor umlauts separate names. A transfer is called "Umbuchung".
    [InlineData("sort=counterparty&ascending=true", "Butter Käse Brot Obst Zinsen Lohn Rück Rate Eintritt")]
    [InlineData("sort=counterparty", "Eintritt Rück Rate Lohn Zinsen Obst Butter Käse Brot")]
    // A transfer belongs to its sender, even when it is seen from the recipient.
    [InlineData("sort=account&ascending=true", "Obst Rate Lohn Butter Käse Brot Eintritt Rück Zinsen")]
    [InlineData("sort=account", "Rück Zinsen Obst Rate Lohn Butter Käse Brot Eintritt")]
    [InlineData("sort=account&ascending=true&accountId=giro", "Obst Rate Lohn Butter Käse Brot Eintritt Rück")]
    // A subcategory follows its parent.
    [InlineData("sort=category&ascending=true", "Eintritt Butter Käse Brot Obst Rück Zinsen Rate Lohn")]
    [InlineData("sort=category", "Obst Butter Käse Brot Eintritt Rück Zinsen Rate Lohn")]
    // A transfer has a sign only as seen from one of its accounts.
    [InlineData("sort=amount&ascending=true", "Butter Käse Brot Eintritt Obst Zinsen Rück Rate Lohn")]
    [InlineData("sort=amount", "Lohn Rate Rück Zinsen Obst Eintritt Butter Käse Brot")]
    [InlineData("sort=amount&ascending=true&accountId=giro", "Butter Käse Brot Eintritt Rate Obst Rück Lohn")]
    public async Task List_is_sorted_by_what_its_rows_show(string query, string purposes)
    {
        HttpClient client = await CreateEntriesAsync();
        Overview? overview = await client.GetFromJsonAsync<Overview>("/api/accounts", _cancellationToken);
        int giro = overview!.Accounts.Single(account => account.Name == "Giro").Id;
        string[] expected = purposes.Split(' ');

        for (var limit = 1; limit <= expected.Length + 1; limit++)
        {
            EntryList? list = await client.GetFromJsonAsync<EntryList>(
                $"/api/transactions?limit={limit}&{query.Replace("giro", $"{giro}")}", _cancellationToken);
            Assert.Equal(expected.Take(limit), list!.Transactions.Select(entry => entry.Purpose));
        }
    }

    /// <summary>Checks that only the names of columns are accepted.</summary>
    /// <param name="sort">The unknown column.</param>
    /// <returns>A task that ends with the test.</returns>
    [Theory]
    [InlineData("purpose")]
    [InlineData("")]
    public async Task Unknown_column_is_refused(string sort)
    {
        HttpClient client = await app.LogInAsNewUserAsync();

        using HttpResponseMessage response = await client.GetAsync(
            $"/api/transactions?sort={sort}", _cancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    /// <summary>
    /// Creates a user with transactions of the accounts "Giro" and "Sparen" and one transfer in each direction.
    /// "Butter" and "Käse" differ only in their purpose and number.
    /// </summary>
    /// <returns>The user's client.</returns>
    private async Task<HttpClient> CreateEntriesAsync()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await CreateAccountAsync(client, "Giro", Iban);
        await CreateAccountAsync(client, "Sparen", Savings);
        await ImportAsync(client, Create("20.12.2026", "0",
            Out("01.12.26", "Zoo", "-30", "Eintritt"),
            Out("02.12.26", "aldi", "-50", "Brot"),
            Out("03.12.26", "aldi", "-50", "Butter"),
            In("04.12.26", "Firma", "40", "Lohn"),
            Row("05.12.26", "Gebucht", "Erika Beispiel", "Erika Beispiel", "Rate", "Ausgang", "-20", iban: Savings),
            Out("06.12.26", "Äpfel Hof", "-5", "Obst"),
            Row("08.12.26", "Gebucht", "Erika Beispiel", "Erika Beispiel", "Rück", "Eingang", "10", iban: Savings)));
        // Imported later, so that its number is higher.
        await ImportAsync(client, Create("20.12.2026", "0", Out("03.12.26", "aldi", "-50", "Käse")));
        await ImportAsync(client, CreateFor(Savings, "20.12.2026", "0", In("07.12.26", "Bank", "1", "Zinsen")));
        int groceries = await CreateCategoryAsync(client, "Lebensmittel");
        await CategorizeAsync(client, "Brot", groceries);
        await CategorizeAsync(client, "Butter", groceries);
        await CategorizeAsync(client, "Käse", groceries);
        await CategorizeAsync(client, "Obst", await CreateCategoryAsync(client, "Apfelmarkt", groceries));
        await CategorizeAsync(client, "Eintritt", await CreateCategoryAsync(client, "Freizeit"));
        return client;
    }
}
