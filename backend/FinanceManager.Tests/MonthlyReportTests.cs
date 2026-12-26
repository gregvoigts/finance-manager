using System.Net.Http.Json;
using static FinanceManager.Tests.TestStatement;

namespace FinanceManager.Tests;

/// <summary>Income and expenses per month of the accounts "Giro" and "Sparen".</summary>
public class MonthlyReportTests(AppFixture app) : IClassFixture<AppFixture>
{
    private const string Savings = "DE75512108001245126199";
    private const int November = 10;
    private const int December = 11;

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    private record Category(int Id, string Name);

    private record Account(int Id, string Name);

    private record Overview(Account[] Accounts);

    private record Entry(int Id, string Purpose);

    private record EntryList(Entry[] Transactions);

    private record Amounts(decimal[] Months, decimal Total);

    private record CategoryRow(string Name, decimal[] Months, decimal Total, SubcategoryRow[] Subcategories);

    private record SubcategoryRow(string? Name, decimal[] Months, decimal Total);

    private record Report(
        int[] Years, int? Year, Amounts Income, Amounts Expenses, Amounts Net, CategoryRow[] Categories,
        Amounts? UncategorizedIncome, Amounts? UncategorizedExpenses);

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
        foreach (var (name, iban) in new[] { ("Giro", Iban), ("Sparen", Savings) })
        {
            (await client.PostAsJsonAsync(
                "/api/accounts", new { name, iban, Balance = 0, BalanceDate = "2026-01-01" }, _cancellationToken))
                .EnsureSuccessStatusCode();
        }

        return client;
    }

    private async Task ImportAsync(HttpClient client, byte[] file)
    {
        using var form = new MultipartFormDataContent { { new ByteArrayContent(file), "file", "umsaetze.csv" } };
        (await client.PostAsync("/api/import", form, _cancellationToken)).EnsureSuccessStatusCode();
    }

    private async Task<int> CreateCategoryAsync(HttpClient client, string name, int? parentId = null)
    {
        (await client.PostAsJsonAsync("/api/categories", new { name, parentId }, _cancellationToken)).EnsureSuccessStatusCode();
        return (await client.GetFromJsonAsync<Category[]>("/api/categories", _cancellationToken))!.Single(c => c.Name == name).Id;
    }

    /// <summary>Purposes must be unique within a test.</summary>
    private async Task CategorizeAsync(HttpClient client, string purpose, int categoryId)
    {
        var list = await client.GetFromJsonAsync<EntryList>("/api/transactions", _cancellationToken);
        var id = list!.Transactions.Single(entry => entry.Purpose == purpose).Id;
        (await client.PutAsJsonAsync($"/api/transactions/{id}/category", new { categoryId }, _cancellationToken))
            .EnsureSuccessStatusCode();
    }

    private async Task<Report> GetReportAsync(HttpClient client, string query = "") =>
        (await client.GetFromJsonAsync<Report>($"/api/monthly-report{query}", _cancellationToken))!;
}
