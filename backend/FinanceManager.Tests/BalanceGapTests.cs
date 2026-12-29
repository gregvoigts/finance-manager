using System.Net.Http.Json;
using static FinanceManager.Tests.TestApi;
using static FinanceManager.Tests.TestStatement;

namespace FinanceManager.Tests;

/// <summary>Reported balances that do not match the booked movements between them.</summary>
public class BalanceGapTests(AppFixture app) : IClassFixture<AppFixture>
{
    private const string Savings = "DE75512108001245126199";

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    private record Gap(DateOnly From, DateOnly To, decimal Difference);

    private record Summary(Gap[] BalanceGaps);

    private record Account(int Id, string Name, Gap[] BalanceGaps);

    private record Overview(Account[] Accounts);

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

    private static DateOnly Day(int day) => new(2026, 12, day);

    private static string ToSavings(string date, string amount) =>
        Row(date, "Gebucht", "Erika Beispiel", "Erika Beispiel", "Sparen", "Ausgang", amount, iban: Savings);

    private async Task ReportBalanceAsync(HttpClient client, string name, int day, decimal balance) =>
        (await PostBalanceAsync(client, (await GetAccountAsync(client, name)).Id, balance, $"2026-12-{day:00}")).EnsureSuccessStatusCode();

    /// <summary>Returns the gaps in the import summary.</summary>
    private static async Task<Gap[]> ImportAsync(HttpClient client, byte[] file) =>
        (await TestApi.ImportAsync<Summary>(client, file)).BalanceGaps;

    private async Task<Gap[]> GetGapsAsync(HttpClient client, string name) => (await GetAccountAsync(client, name)).BalanceGaps;

    private async Task<Account> GetAccountAsync(HttpClient client, string name) =>
        (await client.GetFromJsonAsync<Overview>("/api/accounts", _cancellationToken))!
        .Accounts.Single(account => account.Name == name);
}
