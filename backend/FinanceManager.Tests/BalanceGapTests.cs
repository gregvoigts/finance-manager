using System.Net.Http.Json;
using static FinanceManager.Tests.TestApi;
using static FinanceManager.Tests.TestStatement;

namespace FinanceManager.Tests;

/// <summary>Reported balances that do not match the booked movements between them.</summary>
/// <param name="app">The app under test.</param>
public class BalanceGapTests(AppFixture app) : IClassFixture<AppFixture>
{
    private const string Savings = "DE75512108001245126199";

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    /// <summary>A gap as the import and the account overview return it.</summary>
    /// <param name="From">The date of the earlier reported balance.</param>
    /// <param name="To">The date of the later reported balance.</param>
    /// <param name="Difference">The unexplained change between the two balances, in euros.</param>
    private record Gap(DateOnly From, DateOnly To, decimal Difference);

    /// <summary>The part of an import answer that this test needs.</summary>
    /// <param name="BalanceGaps">The gaps of the account.</param>
    private record Summary(Gap[] BalanceGaps);

    /// <summary>An account in the overview, with the gaps of its balances.</summary>
    /// <param name="Id">The account's number.</param>
    /// <param name="Name">The account's name.</param>
    /// <param name="BalanceGaps">The gaps of the account.</param>
    private record Account(int Id, string Name, Gap[] BalanceGaps);

    /// <summary>The accounts of the user.</summary>
    /// <param name="Accounts">The accounts.</param>
    private record Overview(Account[] Accounts);

    /// <summary>
    /// A gap is shown until the missing movements are imported and disappears afterwards, so that the user sees which
    /// statement is still missing.
    /// </summary>
    [Fact]
    public async Task Gap_is_shown_until_the_missing_movements_are_imported()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await CreateAccountAsync(client, "Giro", Iban, 100, "2026-12-01");

        byte[] incomplete = Create("20.12.2026", "50", Out("15.12.26", "Kino", "-20"));
        Gap[] expected = [new(Day(1), Day(20), -30)];
        Assert.Equal(expected, await ImportAsync(client, incomplete));
        Assert.Equal(expected, await GetGapsAsync(client, "Giro"));

        // The missing statement splits the period, and both parts match.
        Assert.Empty(await ImportAsync(client, Create("10.12.2026", "70", Out("05.12.26", "Hotel", "-30"))));
        Assert.Empty(await GetGapsAsync(client, "Giro"));
    }

    /// <summary>
    /// Reported balances are compared in pairs in date order, however they were entered, so that each period in which
    /// money is missing is shown.
    /// </summary>
    [Fact]
    public async Task Balances_entered_by_hand_are_compared_in_pairs_at_the_end_of_their_days()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await CreateAccountAsync(client, "Giro", Iban, 0, "2026-12-01");
        // Not in the order of their dates.
        await ReportBalanceAsync(client, "Giro", 25, 130.01m);
        await ReportBalanceAsync(client, "Giro", 10, 100);
        await ReportBalanceAsync(client, "Giro", 20, 100);

        Gap[] expected = [new(Day(1), Day(10), 40), new(Day(20), Day(25), 30.01m)];
        Assert.Equal(expected, await ImportAsync(client, Create(
            "01.12.2026", "0",
            Out("01.12.26", "Vor dem ersten Kontostand", "-5"),
            In("10.12.26", "Am Tag des zweiten", "60"),
            Out("15.12.26", "Vorgemerkt", "-7", status: "Vorgemerkt"),
            Out("26.12.26", "Nach dem letzten", "-9"))));
        Assert.Equal(expected, await GetGapsAsync(client, "Giro"));
    }

    /// <summary>
    /// A transfer closes the gap of the account whose statement shows it and opens one on the other account if the
    /// amounts differ, so that a missing statement is reported where it is missing.
    /// </summary>
    [Fact]
    public async Task Transfer_closes_or_causes_a_gap_on_the_other_account()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await CreateAccountAsync(client, "Giro", Iban, 0, "2026-12-01");
        await CreateAccountAsync(client, "Sparen", Savings, 0, "2026-12-01");
        await ReportBalanceAsync(client, "Sparen", 20, 100);
        Assert.Equal([new(Day(1), Day(20), 100)], await GetGapsAsync(client, "Sparen"));

        Assert.Empty(await ImportAsync(client, Create("10.12.2026", "-100", ToSavings("10.12.26", "-100"))));
        Assert.Empty(await GetGapsAsync(client, "Sparen"));

        Assert.Empty(await ImportAsync(client, Create("12.12.2026", "-150", ToSavings("12.12.26", "-50"))));
        Assert.Empty(await GetGapsAsync(client, "Giro"));
        Assert.Equal([new(Day(1), Day(20), -50)], await GetGapsAsync(client, "Sparen"));
    }

    /// <summary>Returns the given day of December 2026.</summary>
    /// <param name="day">The day of the month.</param>
    /// <returns>The date.</returns>
    private static DateOnly Day(int day) => new(2026, 12, day);

    /// <summary>Returns a row of the Giro statement that moves the amount to the Sparen account.</summary>
    /// <param name="date">The booking date in German format.</param>
    /// <param name="amount">The amount in euros, as text.</param>
    /// <returns>The row in the bank's CSV format.</returns>
    private static string ToSavings(string date, string amount) =>
        Row(date, "Gebucht", "Erika Beispiel", "Erika Beispiel", "Sparen", "Ausgang", amount, iban: Savings);

    /// <summary>Reports a balance of the account on a day of December 2026.</summary>
    /// <param name="client">The client of the user.</param>
    /// <param name="name">The name of the account.</param>
    /// <param name="day">The day of the month.</param>
    /// <param name="balance">The balance in euros.</param>
    private async Task ReportBalanceAsync(HttpClient client, string name, int day, decimal balance) =>
        (await PostBalanceAsync(
            client, (await GetAccountAsync(client, name)).Id, balance, $"2026-12-{day:00}")).EnsureSuccessStatusCode();

    /// <summary>Imports a statement and returns the gaps that the import reports for the account.</summary>
    /// <param name="client">The client of the user.</param>
    /// <param name="file">The statement.</param>
    /// <returns>The gaps of the account.</returns>
    private static async Task<Gap[]> ImportAsync(HttpClient client, byte[] file) =>
        (await TestApi.ImportAsync<Summary>(client, file)).BalanceGaps;

    /// <summary>Returns the gaps of the named account in the overview.</summary>
    /// <param name="client">The client of the user.</param>
    /// <param name="name">The name of the account.</param>
    /// <returns>The gaps of the account.</returns>
    private async Task<Gap[]> GetGapsAsync(HttpClient client, string name) =>
        (await GetAccountAsync(client, name)).BalanceGaps;

    /// <summary>Returns the named account from the overview.</summary>
    /// <param name="client">The client of the user.</param>
    /// <param name="name">The name of the account.</param>
    /// <returns>The account.</returns>
    private async Task<Account> GetAccountAsync(HttpClient client, string name) =>
        (await client.GetFromJsonAsync<Overview>("/api/accounts", _cancellationToken))!
        .Accounts.Single(account => account.Name == name);
}
