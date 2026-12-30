using System.Net;
using System.Net.Http.Json;
using static FinanceManager.Tests.TestApi;
using static FinanceManager.Tests.TestStatement;

namespace FinanceManager.Tests;

/// <summary>Everything known about one entry of the list.</summary>
/// <param name="app">The app under test.</param>
public class TransactionDetailsTests(AppFixture app) : IClassFixture<AppFixture>
{
    private const string Savings = "DE75512108001245126199";

    /// <summary>The row of the account "Sparen" for a transfer of 100 euros from the account "Giro".</summary>
    private const string FromGiro =
        "\"12.12.26\";\"13.12.26\";\"Gebucht\";\"Erika Girokonto\";\"Erika\";\"Eingang Rate\";\"Eingang\";" +
        $"\"{Iban}\";\"100\";\"\";\"\";\"\"";

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    /// <summary>One account's view of the entry. See the endpoint for the values.</summary>
    /// <param name="AccountId">The account's number.</param>
    /// <param name="AccountName">The account's name.</param>
    /// <param name="AccountIbans">The account's IBANs, empty without one.</param>
    /// <param name="BookingDate">The booking date.</param>
    /// <param name="ValueDate">The value date.</param>
    /// <param name="Pending">Whether the bank has only announced the entry.</param>
    /// <param name="Amount">The amount in euros, negative when money leaves the account.</param>
    /// <param name="Counterparty">The counterparty's name.</param>
    /// <param name="CounterpartyIban">The counterparty's IBAN, empty without one.</param>
    /// <param name="Purpose">The purpose.</param>
    /// <param name="Original">The statement row, or null without one.</param>
    private record Side(
        int AccountId, string AccountName, string[] AccountIbans, DateOnly BookingDate, DateOnly ValueDate,
        bool Pending, decimal Amount, string Counterparty, string CounterpartyIban, string Purpose, string[]? Original);

    /// <summary>The endpoint's answer.</summary>
    /// <param name="Id">The entry's number.</param>
    /// <param name="CategoryId">The category, or null without one.</param>
    /// <param name="CategorizedBy">Who assigned the category, or null without one.</param>
    /// <param name="Confidence">The AI's confidence in percent, or null.</param>
    /// <param name="Uncertain">Whether the confidence is below the threshold.</param>
    /// <param name="Sides">One side of a transaction, two of a transfer.</param>
    private record Details(
        int Id, int? CategoryId, string? CategorizedBy, int? Confidence, bool Uncertain, Side[] Sides);

    /// <summary>An entry of the list.</summary>
    /// <param name="Id">The entry's number.</param>
    private record Entry(int Id);

    /// <summary>The list.</summary>
    /// <param name="Transactions">Its entries.</param>
    private record EntryList(Entry[] Transactions);

    /// <summary>An account of the user.</summary>
    /// <param name="Id">The account's number.</param>
    /// <param name="Name">The account's name.</param>
    private record Account(int Id, string Name);

    /// <summary>All accounts of the user.</summary>
    /// <param name="Accounts">The accounts.</param>
    private record Overview(Account[] Accounts);

    /// <summary>An error answer.</summary>
    /// <param name="Detail">The message for the user.</param>
    private record Problem(string Detail);

    /// <summary>A transaction has one side with all values of its statement row and the user's category.</summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Transaction_is_returned_with_its_statement_row_and_category()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await CreateAccountAsync(client, "Giro", Iban);
        int fun = await CreateCategoryAsync(client, "Freizeit");
        await ImportAsync(client, Create(
            "20.12.2026",
            "0",
            "\"10.12.26\";\"12.12.26\";\"Vorgemerkt\";\"Erika Beispiel\";\"Kino\";\"Film\";\"Ausgang\";" +
            "\"DE89 3704 0044 0532 0130 00\";\"-1.009,50\";\"\";\"\";\"R 7\""));
        await CategorizeAsync(client, "Film", fun);
        int id = await GetOnlyIdAsync(client);

        Details details = (await client.GetFromJsonAsync<Details>($"/api/transactions/{id}", _cancellationToken))!;

        Assert.Equal(
            (id, fun, "User", null, false),
            (details.Id, details.CategoryId, details.CategorizedBy, details.Confidence, details.Uncertain));
        Side side = Assert.Single(details.Sides);
        Assert.Equal(
            new Side(
                side.AccountId, "Giro", [], new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 12), true, -1009.50m,
                "Kino", "DE89370400440532013000", "Film", null),
            side with { AccountIbans = [], Original = null });
        Assert.Equal([Iban], side.AccountIbans);
        Assert.Equal(
            [
                "10.12.26", "12.12.26", "Vorgemerkt", "Erika Beispiel", "Kino", "Film", "Ausgang",
                "DE89 3704 0044 0532 0130 00", "-1.009,50", "", "", "R 7",
            ],
            side.Original!);
    }

    /// <summary>
    /// Each side of a transfer has the values of its own statement. The sender comes first, although the recipient's
    /// account and statement were added first.
    /// </summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Complete_transfer_is_returned_with_both_sides_and_the_sender_first()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await CreateAccountAsync(client, "Sparen", Savings);
        await CreateAccountAsync(client, "Giro", Iban);
        await ImportAsync(client, CreateFor(Savings, "20.12.2026", "0", FromGiro));
        await ImportAsync(client, Create(
            "20.12.2026",
            "0",
            "\"10.12.26\";\"11.12.26\";\"Vorgemerkt\";\"Erika\";\"Erika Sparkonto\";\"Rate\";\"Ausgang\";" +
            $"\"{Savings}\";\"-100\";\"\";\"\";\"\""));
        int id = await GetOnlyIdAsync(client);
        Overview overview = (await client.GetFromJsonAsync<Overview>("/api/accounts", _cancellationToken))!;
        Dictionary<string, int> ids = overview.Accounts.ToDictionary(account => account.Name, account => account.Id);

        Details details = (await client.GetFromJsonAsync<Details>($"/api/transactions/{id}", _cancellationToken))!;

        Assert.Equal(
            (id, null, null, null, false),
            (details.Id, details.CategoryId, details.CategorizedBy, details.Confidence, details.Uncertain));
        Assert.Equal(
            [
                new Side(
                    ids["Giro"], "Giro", [], new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 11), true, -100,
                    "Erika Sparkonto", Savings, "Rate", null),
                new Side(
                    ids["Sparen"], "Sparen", [], new DateOnly(2026, 12, 12), new DateOnly(2026, 12, 13), false,
                    100, "Erika Girokonto", Iban, "Eingang Rate", null),
            ],
            details.Sides.Select(side => side with { AccountIbans = [], Original = null }));
        Assert.Equal([[Iban], [Savings]], details.Sides.Select(side => side.AccountIbans));
        Assert.Equal(["10.12.26", "12.12.26"], details.Sides.Select(side => side.Original![0]));
    }

    /// <summary>Each side lists all IBANs of its account in the order they were added, not sorted.</summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Several_ibans_of_an_account_are_returned_in_the_order_they_were_added()
    {
        string[] added = ["DE44500105175407324931", "DE12500105170648489890", "DE89370400440532013000"];
        HttpClient client = await app.LogInAsNewUserAsync();
        await CreateAccountAsync(client, "Sparen", Savings);
        Overview overview = (await client.GetFromJsonAsync<Overview>("/api/accounts", _cancellationToken))!;
        int accountId = Assert.Single(overview.Accounts).Id;
        foreach (string iban in added)
        {
            (await PostIbanAsync(client, accountId, iban)).EnsureSuccessStatusCode();
        }

        await CreateAccountAsync(client, "Giro", Iban);
        await ImportAsync(client, CreateFor(Savings, "20.12.2026", "0", FromGiro));
        int id = await GetOnlyIdAsync(client);

        Details details = (await client.GetFromJsonAsync<Details>($"/api/transactions/{id}", _cancellationToken))!;

        Assert.Equal([[Iban], [Savings, .. added]], details.Sides.Select(side => side.AccountIbans));
    }

    /// <summary>
    /// The sender comes first even if only the recipient's statement is known. It has no statement row, and its dates
    /// are those of the recipient.
    /// </summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Half_known_transfer_is_returned_with_the_unknown_sender_first()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await CreateAccountAsync(client, "Sparen", Savings);
        await CreateAccountAsync(client, "Giro", Iban);
        await ImportAsync(client, CreateFor(Savings, "20.12.2026", "0", FromGiro));
        int id = await GetOnlyIdAsync(client);

        Details details = (await client.GetFromJsonAsync<Details>($"/api/transactions/{id}", _cancellationToken))!;

        Assert.Equal(
            [("Giro", Iban, -100m, false), ("Sparen", Savings, 100m, true)],
            details.Sides.Select(side => (
                side.AccountName, Assert.Single(side.AccountIbans), side.Amount, side.Original is not null)));
        Assert.All(details.Sides, side => Assert.Equal(
            (new DateOnly(2026, 12, 12), new DateOnly(2026, 12, 13), false, "Eingang Rate"),
            (side.BookingDate, side.ValueDate, side.Pending, side.Purpose)));
    }

    /// <summary>The answer for another user's entry does not reveal that it exists.</summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Unknown_number_and_another_users_entry_are_refused_alike()
    {
        HttpClient owner = await app.LogInAsNewUserAsync();
        await ImportAsync(owner, Create("20.12.2026", "0", Out("10.12.26", "Kino", "-9")), "Giro");
        int foreignId = await GetOnlyIdAsync(owner);
        HttpClient client = await app.LogInAsNewUserAsync();

        foreach (int id in new[] { foreignId, int.MaxValue })
        {
            HttpResponseMessage response = await client.GetAsync($"/api/transactions/{id}", _cancellationToken);

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Problem? problem = await response.Content.ReadFromJsonAsync<Problem>(_cancellationToken);
            Assert.Equal("Diesen Umsatz gibt es nicht mehr.", problem?.Detail);
        }
    }

    /// <summary>Finds the number of the user's only entry.</summary>
    /// <param name="client">The logged-in user.</param>
    /// <returns>The number.</returns>
    private async Task<int> GetOnlyIdAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<EntryList>("/api/transactions", _cancellationToken))!.Transactions.Single().Id;
}
