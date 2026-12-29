using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using static FinanceManager.Tests.TestApi;
using static FinanceManager.Tests.TestStatement;

namespace FinanceManager.Tests;

/// <summary>Importing statements, apart from transfers and pending movements.</summary>
/// <param name="app">The app under test.</param>
public class ImportTests(AppFixture app) : IClassFixture<AppFixture>
{
    private const string OtherIban = "DE89370400440532013000";

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    /// <summary>The answer of an import, with the fields that these tests check.</summary>
    /// <param name="UnknownIban">The IBAN of a statement whose account is unknown, or null.</param>
    /// <param name="AccountName">The name of the account that the import used, or null.</param>
    /// <param name="New">The number of new transactions.</param>
    /// <param name="AlreadyKnown">The number of rows that were already known.</param>
    private record ImportResult(string? UnknownIban, string? AccountName, int New, int AlreadyKnown);

    /// <summary>An account in the overview.</summary>
    /// <param name="Id">The account's number.</param>
    /// <param name="Name">The account's name.</param>
    /// <param name="Ibans">The account's IBANs, empty without one.</param>
    /// <param name="Balance">The booked balance in euros.</param>
    /// <param name="BalanceDate">The date of the balance.</param>
    /// <param name="ReportedBalance">The newest reported balance in euros.</param>
    /// <param name="ReportedDate">The date of the newest reported balance.</param>
    private record Account(
        int Id, string Name, string[] Ibans, decimal Balance, DateOnly BalanceDate, decimal ReportedBalance,
        DateOnly ReportedDate);

    /// <summary>The overview of the accounts.</summary>
    /// <param name="Accounts">The accounts.</param>
    /// <param name="Total">The sum of their balances in euros.</param>
    private record Overview(Account[] Accounts, decimal Total);

    /// <summary>A transaction in the list.</summary>
    /// <param name="Id">The number of the transaction.</param>
    /// <param name="AccountName">The name of the account that lists it.</param>
    /// <param name="BookingDate">The booking date.</param>
    /// <param name="ValueDate">The value date.</param>
    /// <param name="Counterparty">The counterparty.</param>
    /// <param name="CounterpartyIban">The IBAN of the counterparty.</param>
    /// <param name="Purpose">The purpose text.</param>
    /// <param name="Amount">The amount in euros.</param>
    private record Transaction(
        int Id, string AccountName, DateOnly BookingDate, DateOnly ValueDate, string Counterparty,
        string CounterpartyIban, string Purpose, decimal Amount);

    /// <summary>The answer of the transaction list.</summary>
    /// <param name="Transactions">The transactions of the page.</param>
    /// <param name="Total">The number of all matching transactions.</param>
    private record TransactionList(Transaction[] Transactions, int Total);

    /// <summary>
    /// The first import of an account asks for its name. With a valid one, it creates the account with the statement's
    /// IBAN and adds the rows.
    /// </summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Unknown_iban_offers_to_create_the_account_and_saves_nothing_before()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        // The row's IBAN is just as unknown, but only the statement's own one is offered.
        byte[] file = Create(
            "22.12.2026", "200,55", Out("21.12.26", "Bäckerei", "-27"), In("01.12.26", "Beispiel GmbH", "1.000,00"));

        Assert.Equal(Iban, (await ImportAsync(client, file)).UnknownIban);
        Assert.Empty((await GetOverviewAsync(client)).Accounts);
        Assert.Equal(
            HttpStatusCode.BadRequest, (await PostStatementAsync(client, file, new string('x', 101))).StatusCode);
        Assert.Empty((await GetOverviewAsync(client)).Accounts);

        Assert.Equal(new ImportResult(null, "Girokonto", 2, 0), await ImportAsync(client, file, " Girokonto "));

        Account account = (await GetOverviewAsync(client)).Accounts.Single();
        Assert.Equal(
            ("Girokonto", 200.55m, new DateOnly(2026, 12, 22)), (account.Name, account.Balance, account.BalanceDate));
        Assert.Equal([Iban], account.Ibans);
        Assert.Collection(
            (await ListAsync(client)).Transactions,
            bakery => Assert.Equal(
                ("Girokonto", new DateOnly(2026, 12, 21), new DateOnly(2026, 12, 21), "Bäckerei", OtherIban,
                    "Einkauf", -27m),
                (bakery.AccountName, bakery.BookingDate, bakery.ValueDate, bakery.Counterparty, bakery.CounterpartyIban,
                    bakery.Purpose, bakery.Amount)),
            salary => Assert.Equal(("Beispiel GmbH", 1000m), (salary.Counterparty, salary.Amount)));
    }

    /// <summary>
    /// Rows that were already imported are added once, even when statements overlap, but identical purchases within one
    /// statement are kept, because two identical purchases on one day are two purchases.
    /// </summary>
    [Fact]
    public async Task Repeated_and_overlapping_rows_are_added_once_and_identical_purchases_are_kept()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        string coffee = Out("10.12.26", "Café", "-3,50");
        string rent = Out("01.12.26", "Vermieter", "-800");

        Assert.Equal(
            new ImportResult(null, "Giro", 2, 0),
            await ImportAsync(client, Create("10.12.2026", "100", coffee, rent), "Giro"));
        Assert.Equal(
            new ImportResult(null, "Giro", 0, 2), await ImportAsync(client, Create("10.12.2026", "100", coffee, rent)));
        // Two identical rows in the file and one in the database add exactly one.
        byte[] overlapping = Create("15.12.2026", "90", Out("15.12.26", "Kino", "-6,50"), coffee, coffee);
        Assert.Equal(new ImportResult(null, "Giro", 2, 1), await ImportAsync(client, overlapping));
        Assert.Equal(new ImportResult(null, "Giro", 0, 3), await ImportAsync(client, overlapping));

        Assert.Equal(4, (await ListAsync(client)).Total);
    }

    /// <summary>
    /// Rows that differ in any column except the status are different movements, so that a changed amount, date or text
    /// is imported as a new row instead of being taken for a known one.
    /// </summary>
    [Fact]
    public async Task Every_column_except_the_status_distinguishes_rows()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        string original = Out("10.12.26", "Café", "-3,50");
        await ImportAsync(client, Create("10.12.2026", "100", original), "Giro");

        int count = original.Split(';').Length;
        for (int column = 0; column < count; column++)
        {
            if (column is 2 or 6)
            {
                // The status is not compared, and the direction cannot change alone.
                continue;
            }

            string[] fields = original.Split(';');
            fields[column] = column switch
            {
                0 or 1 => "\"09.12.26\"",
                8 => "\"-3,51\"",
                _ => "\"anders\"",
            };
            ImportResult result = await ImportAsync(client, Create("10.12.2026", "100", string.Join(';', fields)));
            Assert.Equal((column, 1, 0), (column, result.New, result.AlreadyKnown));
        }
    }

    /// <summary>
    /// Simultaneous imports of the same statement create one account and no duplicate rows, so that a double click on
    /// import does not double the transactions.
    /// </summary>
    [Fact]
    public async Task Simultaneous_imports_create_one_account_and_no_duplicates()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        byte[] file = Create("22.12.2026", "1", Out("21.12.26", "Bäckerei", "-27"), Out("20.12.26", "Kino", "-9"));

        ImportResult[] results =
            await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => ImportAsync(client, file, "Giro")));

        Assert.Single(results, new ImportResult(null, "Giro", 2, 0));
        Assert.Equal(9, results.Count(result => result == new ImportResult(null, "Giro", 0, 2)));
        Assert.Single((await GetOverviewAsync(client)).Accounts);
        Assert.Equal(2, (await ListAsync(client)).Total);
    }

    /// <summary>
    /// One invalid row rejects the whole file and names its line, and nothing of the file is saved, so that a
    /// half-imported statement cannot exist.
    /// </summary>
    [Fact]
    public async Task Invalid_row_rejects_the_whole_file()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await ImportAsync(client, Create("01.12.2026", "100"), "Giro");
        string valid = Out("21.12.26", "Bäckerei", "-27");

        Assert.StartsWith(
            "Zeile 7: ", await RefusedAsync(Create("22.12.2026", "1", valid, Out("20.12.26", "Kino", "9"))));
        Assert.StartsWith("Zeile 7: ", await RefusedAsync(
            Create("22.12.2026", "1", valid, Out("20.12.26", "Kino", "-9", status: "Storniert"))));

        Assert.Equal(0, (await ListAsync(client)).Total);
        Assert.Equal(100, (await GetOverviewAsync(client)).Total);

        // Posts the file, expects a refusal and returns the German message.
        async Task<string> RefusedAsync(byte[] file)
        {
            HttpResponseMessage response = await PostStatementAsync(client, file);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            return await GetProblemAsync(response);
        }
    }

    /// <summary>
    /// Missing and oversized files are refused with German messages, which are shown to the user as they are.
    /// </summary>
    [Fact]
    public async Task Missing_and_oversized_files_are_refused_in_german()
    {
        HttpClient client = await app.LogInAsNewUserAsync();

        HttpResponseMessage tooLarge = await PostStatementAsync(client, new byte[5 * 1024 * 1024 + 1]);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, tooLarge.StatusCode);
        Assert.Contains("größer als 5 MB", await GetProblemAsync(tooLarge));

        using var form = new MultipartFormDataContent { { new StringContent("Giro"), "accountName" } };
        HttpResponseMessage missing = await client.PostAsync("/api/import", form, _cancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Contains("Umsatzliste", await GetProblemAsync(missing));
    }

    /// <summary>
    /// The balance of any day is the newest reported balance plus or minus the movements in between, and an older
    /// statement does not replace the newest balance, so that the overview always shows the latest reported balance.
    /// </summary>
    [Fact]
    public async Task Balance_is_calculated_forward_and_backward_from_the_newest_reported_one()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await ImportAsync(
            client,
            Create(
                "20.12.2026", "100",
                Out("20.12.26", "A", "-10"), Out("15.12.26", "B", "-20"), In("10.12.26", "C", "50")),
            "Giro");

        Assert.Equal(100, await BalanceOnAsync("2026-12-20"));
        Assert.Equal(110, await BalanceOnAsync("2026-12-19"));
        Assert.Equal(110, await BalanceOnAsync("2026-12-15"));
        Assert.Equal(130, await BalanceOnAsync("2026-12-14"));
        Assert.Equal(80, await BalanceOnAsync("2026-12-09"));
        Assert.Equal(100, await BalanceOnAsync("2026-12-24"));

        // An older statement contributes rows, also later ones, and its own reported balance, without replacing
        // the newest one.
        await ImportAsync(client, Create("12.12.2026", "999", Out("22.12.26", "D", "-5"), Out("08.12.26", "E", "-1")));

        Assert.Equal(100, await BalanceOnAsync("2026-12-20"));
        Assert.Equal(100, await BalanceOnAsync("2026-12-21"));
        Assert.Equal(95, await BalanceOnAsync("2026-12-22"));
        Assert.Equal(81, await BalanceOnAsync("2026-12-07"));
        Overview latest = await GetOverviewAsync(client);
        Assert.Equal(95, latest.Total);
        Account account = latest.Accounts.Single();
        Assert.Equal((95, new DateOnly(2026, 12, 22)), (account.Balance, account.BalanceDate));
        Assert.Equal((100, new DateOnly(2026, 12, 20)), (account.ReportedBalance, account.ReportedDate));

        // Returns the total on the given day, after checking that the list reports that day.
        async Task<decimal> BalanceOnAsync(string date)
        {
            Overview overview = await GetOverviewAsync(client, $"?date={date}");
            Assert.Equal(DateOnly.Parse(date), overview.Accounts.Single().BalanceDate);
            return overview.Total;
        }
    }

    /// <summary>
    /// Transactions can be searched by counterparty, purpose, IBAN and account name, and filtered by account and date,
    /// and the list is paged, so that a user finds an entry quickly.
    /// </summary>
    [Fact]
    public async Task Transactions_can_be_searched_and_filtered()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await ImportAsync(
            client,
            Create(
                "20.12.2026", "0", Out("20.12.26", "Bäckerei Korn", "-1", "100% Dinkel"),
                Out("10.12.26", "Kino", "-2", "Abend")),
            "Giro");
        await ImportAsync(
            client,
            CreateFor("DE75512108001245126199", "20.12.2026", "0", In("15.12.26", "Bank", "3", "Zinsen")),
            "Sparen");
        int savings = (await GetOverviewAsync(client)).Accounts.Single(account => account.Name == "Sparen").Id;

        Assert.Equal(["Bäckerei Korn", "Bank", "Kino"], await FindAsync(""));
        Assert.Equal(["Bäckerei Korn"], await FindAsync("?search=" + Uri.EscapeDataString(" BÄCKEREI ")));
        Assert.Equal(["Bäckerei Korn"], await FindAsync("?search=" + Uri.EscapeDataString("0% d")));
        Assert.Empty(await FindAsync("?search=" + Uri.EscapeDataString("K%o")));
        Assert.Equal(["Kino"], await FindAsync("?search=abend"));
        Assert.Equal(3, (await FindAsync("?search=de89%203704")).Length);
        Assert.Equal(["Bank"], await FindAsync($"?accountId={savings}"));
        Assert.Equal(["Bank", "Kino"], await FindAsync("?to=2026-12-15"));
        Assert.Equal(["Bäckerei Korn", "Bank"], await FindAsync("?from=2026-12-15"));
        Assert.Empty(await FindAsync($"?accountId={savings}&search=kino"));

        TransactionList page = await ListAsync(client, "?limit=2");
        Assert.Equal((2, 3), (page.Transactions.Length, page.Total));

        // Returns the counterparties of the transactions that match the query string.
        async Task<string[]> FindAsync(string query) =>
            [.. (await ListAsync(client, query)).Transactions.Select(transaction => transaction.Counterparty)];
    }

    /// <summary>
    /// Users never see each other's imported data, and their statements cannot be imported without a login, so that the
    /// accounts of different users stay apart.
    /// </summary>
    [Fact]
    public async Task Users_do_not_share_imported_data()
    {
        byte[] file = Create("22.12.2026", "1", Out("21.12.26", "Bäckerei", "-27"));
        HttpClient owner = await app.LogInAsNewUserAsync();
        await ImportAsync(owner, file, "Giro");
        int accountId = (await GetOverviewAsync(owner)).Accounts.Single().Id;
        HttpClient other = await app.LogInAsNewUserAsync();

        Assert.Equal(0, (await ListAsync(other)).Total);
        Assert.Equal(0, (await ListAsync(other, $"?accountId={accountId}")).Total);
        Assert.Equal(Iban, (await ImportAsync(other, file)).UnknownIban);
        Assert.Equal(new ImportResult(null, "Meins", 1, 0), await ImportAsync(other, file, "Meins"));
        Assert.Equal(1, (await ListAsync(owner)).Total);

        HttpClient anonymous = app.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostStatementAsync(anonymous, file)).StatusCode);
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await anonymous.GetAsync("/api/transactions", _cancellationToken)).StatusCode);
    }

    /// <summary>Imports a statement with the given client.</summary>
    /// <param name="client">The client of the user.</param>
    /// <param name="file">The statement.</param>
    /// <param name="accountName">The name for a new account if the IBAN is unknown, or null.</param>
    /// <returns>The answer of the import.</returns>
    private static Task<ImportResult> ImportAsync(HttpClient client, byte[] file, string? accountName = null) =>
        TestApi.ImportAsync<ImportResult>(client, file, accountName);

    /// <summary>Returns the German message of a problem answer.</summary>
    /// <param name="response">The response with the problem.</param>
    /// <returns>The message in the detail field.</returns>
    private async Task<string> GetProblemAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>(_cancellationToken)).GetProperty("detail").GetString()!;

    /// <summary>Returns the overview of the accounts, filtered by the query string.</summary>
    /// <param name="client">The client of the user.</param>
    /// <param name="query">The query string, which may be empty.</param>
    /// <returns>The overview.</returns>
    private async Task<Overview> GetOverviewAsync(HttpClient client, string query = "") =>
        (await client.GetFromJsonAsync<Overview>("/api/accounts" + query, _cancellationToken))!;

    /// <summary>Returns the transactions, filtered by the query string.</summary>
    /// <param name="client">The client of the user.</param>
    /// <param name="query">The query string, which may be empty.</param>
    /// <returns>The answer of the transaction list.</returns>
    private async Task<TransactionList> ListAsync(HttpClient client, string query = "") =>
        (await client.GetFromJsonAsync<TransactionList>("/api/transactions" + query, _cancellationToken))!;
}
