using System.Net;
using System.Net.Http.Json;
using static FinanceManager.Tests.TestApi;
using static FinanceManager.Tests.TestStatement;

namespace FinanceManager.Tests;

/// <summary>
/// Income and expenses per month of the accounts "Giro" and "Sparen", in the report and in the list filtered by type.
/// </summary>
/// <param name="app">The app under test.</param>
public class MonthlyReportTests(AppFixture app) : IClassFixture<AppFixture>
{
    private const string Savings = "DE75512108001245126199";
    private const int November = 10;
    private const int December = 11;

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    private record Account(int Id, string Name);

    private record Overview(Account[] Accounts);

    private record Amounts(decimal[] Months, decimal Total);

    private record CategoryRow(string Name, decimal[] Months, decimal Total, SubcategoryRow[] Subcategories);

    private record SubcategoryRow(string? Name, decimal[] Months, decimal Total);

    private record Report(
        int[] Years, int? Year, Amounts Income, Amounts Expenses, Amounts Net, CategoryRow[] Categories,
        Amounts? UncategorizedIncome, Amounts? UncategorizedExpenses);

    /// <summary>An entry of the transaction list.</summary>
    /// <param name="Purpose">The purpose, unique within the test data.</param>
    /// <param name="Amount">The amount in euros, negative when money leaves the account.</param>
    private record Entry(string Purpose, decimal Amount);

    /// <summary>The transaction list.</summary>
    /// <param name="Transactions">The matching entries, newest first.</param>
    private record EntryList(Entry[] Transactions);

    [Fact]
    public async Task Refund_reduces_the_expenses_of_its_category()
    {
        var client = await CreateAccountsAsync();
        var clothes = await CreateCategoryAsync(client, "Kleidung");
        await ImportAsync(client, Giro(Out("10.12.26", "Laden", "-50", "Jacke"), In("12.12.26", "Laden", "20", "Erstattung")));
        await CategorizeAsync(client, "Jacke", clothes);
        await CategorizeAsync(client, "Erstattung", clothes);

        var report = await GetReportAsync(client);

        Assert.Equal(-30, report.Categories.Single(row => row.Name == "Kleidung").Months[December]);
        AssertMonth(report, December, income: 0, expenses: 30);
    }

    [Fact]
    public async Task Subcategories_add_up_to_their_parent_which_counts_as_income_or_expense_as_a_whole()
    {
        var client = await CreateAccountsAsync();
        var housing = await CreateCategoryAsync(client, "Haus");
        var rent = await CreateCategoryAsync(client, "Miete", housing);
        var sublet = await CreateCategoryAsync(client, "Untermiete", housing);
        await ImportAsync(client, Giro(
            Out("10.11.26", "A", "-800", "M11"), In("11.11.26", "B", "300", "U11"), Out("12.11.26", "C", "-25,50", "Lampe"),
            Out("10.12.26", "A", "-100", "M12"), In("11.12.26", "B", "300", "U12")));
        await CategorizeAsync(client, "M11", rent);
        await CategorizeAsync(client, "M12", rent);
        await CategorizeAsync(client, "U11", sublet);
        await CategorizeAsync(client, "U12", sublet);
        await CategorizeAsync(client, "Lampe", housing);

        var report = await GetReportAsync(client);

        var parent = report.Categories.Single();
        Assert.Equal((-525.5m, 200m, -325.5m), (parent.Months[November], parent.Months[December], parent.Total));
        Assert.Equal(
            [("Miete", -800m, -100m), ("Untermiete", 300m, 300m), (null, -25.5m, 0m)],
            parent.Subcategories.OrderBy(row => row.Name is null).ThenBy(row => row.Name)
                .Select(row => (row.Name, row.Months[November], row.Months[December])));
        AssertMonth(report, November, income: 0, expenses: 525.5m);
        AssertMonth(report, December, income: 200, expenses: 0);
    }

    [Fact]
    public async Task Uncategorized_transactions_form_their_own_group_and_are_not_netted()
    {
        var client = await CreateAccountsAsync();
        await ImportAsync(client, Giro(Out("10.12.26", "Laden", "-50"), In("12.12.26", "Firma", "2000")));

        var report = await GetReportAsync(client);

        Assert.Empty(report.Categories);
        Assert.Equal(2000, report.UncategorizedIncome!.Months[December]);
        Assert.Equal(-50, report.UncategorizedExpenses!.Months[December]);
        AssertMonth(report, December, income: 2000, expenses: 50);
    }

    [Fact]
    public async Task Booking_date_sets_the_month_and_pending_transactions_count()
    {
        var client = await CreateAccountsAsync();
        var valuedLater = Out("30.11.26", "A", "-10").Replace("\"30.11.26\";\"30.11.26\"", "\"30.11.26\";\"01.12.26\"");
        await ImportAsync(client, Giro(valuedLater, Out("01.12.26", "B", "-5", status: "Vorgemerkt")));

        var report = await GetReportAsync(client);

        AssertMonth(report, November, income: 0, expenses: 10);
        AssertMonth(report, December, income: 0, expenses: 5);
        AssertMonth(report, 0, income: 0, expenses: 0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Transfers_never_count_even_if_one_of_their_accounts_is_hidden(bool complete)
    {
        var client = await CreateAccountsAsync();
        await ImportAsync(client, Giro(
            Row("10.12.26", "Gebucht", "Erika Beispiel", "Erika Beispiel", "Rate", "Ausgang", "-100", iban: Savings),
            Out("10.12.26", "Kino", "-9")));
        if (complete)
        {
            await ImportAsync(client, Sparen(
                Row("10.12.26", "Gebucht", "Erika Beispiel", "Erika Beispiel", "Rate", "Eingang", "100", iban: Iban)));
        }

        var (giro, savings) = (await GetAccountIdAsync(client, "Giro"), await GetAccountIdAsync(client, "Sparen"));

        AssertMonth(await GetReportAsync(client), December, income: 0, expenses: 9);
        AssertMonth(await GetReportAsync(client, $"?hiddenAccountId={savings}"), December, income: 0, expenses: 9);
        AssertMonth(await GetReportAsync(client, $"?hiddenAccountId={giro}"), December, income: 0, expenses: 0);
    }

    [Fact]
    public async Task Hidden_accounts_do_not_count_and_do_not_change_the_year()
    {
        var client = await CreateAccountsAsync();
        await ImportAsync(client, Giro(Out("10.12.26", "Kino", "-9")));
        await ImportAsync(client, CreateForPeriod(
            "01.09.2025 - 20.12.2026", Savings, "20.12.2026", "0", In("31.12.25", "Bank", "3", "Zinsen")));
        var (giro, savings) = (await GetAccountIdAsync(client, "Giro"), await GetAccountIdAsync(client, "Sparen"));

        var newest = await GetReportAsync(client);
        Assert.Equal([2026, 2025], newest.Years);
        Assert.Equal(2026, newest.Year);
        AssertMonth(newest, December, income: 0, expenses: 9);
        AssertMonth(await GetReportAsync(client, "?year=2025"), December, income: 3, expenses: 0);

        var withoutGiro = await GetReportAsync(client, $"?hiddenAccountId={giro}");
        Assert.Equal(2026, withoutGiro.Year);
        AssertMonth(withoutGiro, December, income: 0, expenses: 0);

        var empty = await GetReportAsync(client, $"?year=2025&hiddenAccountId={giro}&hiddenAccountId={savings}");
        Assert.Equal([2026, 2025], empty.Years);
        Assert.Equal(0, empty.Net.Total);
        Assert.Null(empty.UncategorizedIncome);
    }

    [Fact]
    public async Task Another_users_transactions_do_not_count()
    {
        await ImportAsync(await CreateAccountsAsync(), Giro(Out("10.12.26", "Kino", "-9")));

        var report = await GetReportAsync(await CreateAccountsAsync());

        Assert.Empty(report.Years);
        Assert.Null(report.Year);
        Assert.Equal(0, report.Net.Total);
    }

    /// <summary>Checks that the list knows transfers as a type of their own and refuses types it does not know.</summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task List_is_filtered_by_transfers_and_refuses_an_unknown_type()
    {
        HttpClient client = await CreateMixedYearAsync();

        Assert.Equal(["Rate"], await ListPurposesAsync(client, "?type=transfer"));
        foreach (string type in new[] { "unknown", "0", "" })
        {
            using HttpResponseMessage response = await client.GetAsync($"/api/transactions?type={type}", _cancellationToken);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
    }

    /// <summary>Checks the list against the report for each month and the year, with all accounts and without one.</summary>
    /// <param name="hidden">Whether the account "Sparen" is hidden.</param>
    /// <param name="income">The expected income of the year in euros.</param>
    /// <param name="expenses">The expected expenses of the year in euros, as a positive amount.</param>
    /// <returns>A task that ends with the test.</returns>
    [Theory]
    [InlineData(false, 2000, 604)]
    [InlineData(true, 2200, 554)]
    public async Task Listed_income_and_expenses_add_up_to_the_report(bool hidden, decimal income, decimal expenses)
    {
        HttpClient client = await CreateMixedYearAsync();
        int giro = await GetAccountIdAsync(client, "Giro");
        int savings = await GetAccountIdAsync(client, "Sparen");
        string accounts = hidden ? $"&accountId={giro}" : "";

        Report report = await GetReportAsync(client, hidden ? $"?hiddenAccountId={savings}" : "");

        Assert.Equal((income, expenses), (report.Income.Total, report.Expenses.Total));
        await AssertListAsync(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), report.Income.Total, report.Expenses.Total);
        for (var month = 0; month < 12; month++)
        {
            DateOnly first = new DateOnly(2026, 1, 1).AddMonths(month);
            await AssertListAsync(
                first, first.AddMonths(1).AddDays(-1), report.Income.Months[month], report.Expenses.Months[month]);
        }

        async Task AssertListAsync(DateOnly from, DateOnly to, decimal expectedIncome, decimal expectedExpenses)
        {
            var period = $"&from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}{accounts}";
            Entry[] incoming = await ListAsync(client, $"?type=income{period}");
            Entry[] outgoing = await ListAsync(client, $"?type=expense{period}");
            Assert.Equal(
                (expectedIncome, -expectedExpenses),
                (incoming.Sum(entry => entry.Amount), outgoing.Sum(entry => entry.Amount)));
        }
    }

    /// <summary>
    /// Checks that a transaction's type depends on its top-level category's whole month in the selected accounts, and on
    /// no other filter.
    /// </summary>
    /// <param name="query">The filters. "giro" stands for the id of that account.</param>
    /// <param name="purposes">The purposes of the entries expected, in the order of the list.</param>
    /// <returns>A task that ends with the test.</returns>
    [Theory]
    // The sublet outweighs the rent, but only without the repair that was paid from the other account.
    [InlineData("type=income&accountId=giro&from=2026-12-10&to=2026-12-10", "Miete Dezember")]
    [InlineData("type=income&from=2026-12-10&to=2026-12-11")]
    [InlineData("type=expense&from=2026-12-11&to=2026-12-11", "Untermiete Dezember")]
    // A refund in a category with a deficit.
    [InlineData("type=expense&search=Erstattung", "Erstattung")]
    [InlineData("type=income&search=Erstattung")]
    // The pending transaction turns the side job's surplus into a deficit.
    [InlineData("type=expense&search=Nebenjob", "Nebenjob Material", "Nebenjob Lohn")]
    // Sums and amounts of zero.
    [InlineData("type=expense&search=Auslage", "Auslage zurück", "Auslage")]
    [InlineData("type=expense&search=Kontoabschluss", "Kontoabschluss")]
    // Uncategorized transactions count by their own sign.
    [InlineData("type=income&uncategorized=true", "Gehalt")]
    [InlineData("type=expense&uncategorized=true", "Film", "Kontoabschluss")]
    public async Task Type_depends_only_on_the_whole_month_and_the_selected_accounts(string query, params string[] purposes)
    {
        HttpClient client = await CreateMixedYearAsync();
        int giro = await GetAccountIdAsync(client, "Giro");

        Assert.Equal(purposes, await ListPurposesAsync(client, $"?{query.Replace("giro", $"{giro}")}"));
    }

    /// <summary>
    /// Creates a user whose November and December 2026 hold every case that income and expenses distinguish: "Haus" with
    /// subcategories that has a deficit in November and, only without the account "Sparen", a surplus in December; a
    /// refund; a pending transaction that decides its category's sign; sums and amounts of zero; uncategorized
    /// transactions of both signs; and a transfer.
    /// </summary>
    /// <returns>The user's client.</returns>
    private async Task<HttpClient> CreateMixedYearAsync()
    {
        HttpClient client = await CreateAccountsAsync();
        int housing = await CreateCategoryAsync(client, "Haus");
        int rent = await CreateCategoryAsync(client, "Miete", housing);
        int sublet = await CreateCategoryAsync(client, "Untermiete", housing);
        int clothes = await CreateCategoryAsync(client, "Kleidung");
        int sideJob = await CreateCategoryAsync(client, "Nebenjob");
        int advances = await CreateCategoryAsync(client, "Auslagen");
        await ImportAsync(client, Giro(
            Out("10.11.26", "A", "-800", "Miete November"),
            In("11.11.26", "B", "300", "Untermiete November"),
            In("12.11.26", "C", "30", "Nebenjob Lohn"),
            Out("13.11.26", "D", "-40", "Nebenjob Material", "Vorgemerkt"),
            Out("14.11.26", "E", "-7", "Auslage"),
            In("15.11.26", "E", "7", "Auslage zurück"),
            Out("16.11.26", "Bank", "0", "Kontoabschluss"),
            Out("10.12.26", "A", "-100", "Miete Dezember"),
            In("11.12.26", "B", "300", "Untermiete Dezember"),
            Out("12.12.26", "Laden", "-55", "Jacke"),
            In("13.12.26", "Laden", "20", "Erstattung"),
            In("14.12.26", "Firma", "2000", "Gehalt"),
            Out("15.12.26", "Kino", "-9", "Film"),
            Row("16.12.26", "Gebucht", "Erika Beispiel", "Erika Beispiel", "Rate", "Ausgang", "-100", iban: Savings)));
        await ImportAsync(client, Sparen(
            Out("12.12.26", "F", "-250", "Reparatur"),
            Row("16.12.26", "Gebucht", "Erika Beispiel", "Erika Beispiel", "Rate", "Eingang", "100", iban: Iban)));
        await CategorizeAsync(client, "Miete November", rent);
        await CategorizeAsync(client, "Miete Dezember", rent);
        await CategorizeAsync(client, "Untermiete November", sublet);
        await CategorizeAsync(client, "Untermiete Dezember", sublet);
        await CategorizeAsync(client, "Reparatur", housing);
        await CategorizeAsync(client, "Jacke", clothes);
        await CategorizeAsync(client, "Erstattung", clothes);
        await CategorizeAsync(client, "Nebenjob Lohn", sideJob);
        await CategorizeAsync(client, "Nebenjob Material", sideJob);
        await CategorizeAsync(client, "Auslage", advances);
        await CategorizeAsync(client, "Auslage zurück", advances);
        return client;
    }

    /// <summary>Requests the transaction list, which must be accepted.</summary>
    /// <param name="client">The user's client.</param>
    /// <param name="query">The filters, starting with a question mark.</param>
    /// <returns>The first 200 entries, newest first.</returns>
    private async Task<Entry[]> ListAsync(HttpClient client, string query) =>
        (await client.GetFromJsonAsync<EntryList>($"/api/transactions{query}", _cancellationToken))!.Transactions;

    /// <summary>Requests the transaction list, which must be accepted.</summary>
    /// <param name="client">The user's client.</param>
    /// <param name="query">The filters, starting with a question mark.</param>
    /// <returns>The purposes of the first 200 entries, newest first.</returns>
    private async Task<string[]> ListPurposesAsync(HttpClient client, string query) =>
        [.. (await ListAsync(client, query)).Select(entry => entry.Purpose)];

    private async Task<int> GetAccountIdAsync(HttpClient client, string name) =>
        (await client.GetFromJsonAsync<Overview>("/api/accounts", _cancellationToken))!
            .Accounts.Single(account => account.Name == name).Id;

    private static void AssertMonth(Report report, int month, decimal income, decimal expenses) =>
        Assert.Equal(
            (income, expenses, income - expenses),
            (report.Income.Months[month], report.Expenses.Months[month], report.Net.Months[month]));

    private static byte[] Giro(params string[] rows) => Create("20.12.2026", "0", rows);

    private static byte[] Sparen(params string[] rows) => CreateFor(Savings, "20.12.2026", "0", rows);

    private async Task<HttpClient> CreateAccountsAsync()
    {
        var client = await app.LogInAsNewUserAsync();
        await CreateAccountAsync(client, "Giro", Iban);
        await CreateAccountAsync(client, "Sparen", Savings);
        return client;
    }

    private async Task<Report> GetReportAsync(HttpClient client, string query = "") =>
        (await client.GetFromJsonAsync<Report>($"/api/monthly-report{query}", _cancellationToken))!;
}
