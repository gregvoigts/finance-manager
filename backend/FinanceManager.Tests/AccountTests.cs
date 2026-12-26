using System.Globalization;
using System.Net;
using System.Net.Http.Json;

namespace FinanceManager.Tests;

public class AccountTests(AppFixture app) : IClassFixture<AppFixture>
{
    private const string Iban = "DE02120300000000202051";

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    private record Account(int Id, string Name, string? Iban, decimal Balance, DateOnly BalanceDate);

    private record Overview(Account[] Accounts, decimal Total);

    [Fact]
    public async Task Overview_shows_each_account_and_the_total()
    {
        var client = await app.LogInAsNewUserAsync();
        Assert.Equal(0, (await GetOverviewAsync(client)).Total);

        await CreateAsync(client, " Girokonto ", "de02 1203 0000 0000 2020 51", 200.55m, "2026-12-22");
        await CreateAsync(client, "Bargeld", "", -0.10m, "2026-12-01");

        var overview = await GetOverviewAsync(client);
        Assert.Equal(200.45m, overview.Total);
        Assert.Collection(
            overview.Accounts,
            cash => Assert.Equal(("Bargeld", null, -0.10m), (cash.Name, cash.Iban, cash.Balance)),
            giro => Assert.Equal(
                ("Girokonto", Iban, 200.55m, new DateOnly(2026, 12, 22)),
                (giro.Name, giro.Iban, giro.Balance, giro.BalanceDate)));
    }

    [Fact]
    public async Task Only_one_of_many_simultaneous_accounts_with_the_same_iban_is_created()
    {
        var client = await app.LogInAsNewUserAsync();
        string[] spellings = [Iban, Iban.ToLowerInvariant(), "DE02 1203 0000 0000 2020 51", " de02\u00a01203 00000000202051 "];

        var responses = await Task.WhenAll(Enumerable.Range(0, 12).Select(i =>
            PostAccountAsync(client, $"Konto {i}", spellings[i % spellings.Length], 1, "2026-12-01")));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.NoContent);
        Assert.Equal(11, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Single((await GetOverviewAsync(client)).Accounts);

        // The IBAN is unique per user, not across users.
        await CreateAsync(await app.LogInAsNewUserAsync(), "Gemeinschaftskonto", Iban, 1, "2026-12-01");
    }

    [Theory]
    [InlineData(" ", Iban, "1", "2026-12-01")]
    [InlineData("Konto", "DE02", "1", "2026-12-01")]
    [InlineData("Konto", null, null, "2026-12-01")]
    [InlineData("Konto", null, "0.001", "2026-12-01")]
    [InlineData("Konto", null, "1", null)]
    [InlineData("Konto", null, "1", "2999-01-01")]
    public async Task Invalid_account_is_refused(string name, string? iban, string? balance, string? date)
    {
        var client = await app.LogInAsNewUserAsync();
        decimal? amount = balance is null ? null : decimal.Parse(balance, CultureInfo.InvariantCulture);

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAccountAsync(client, name, iban, amount, date)).StatusCode);
        Assert.Empty((await GetOverviewAsync(client)).Accounts);
    }

    [Fact]
    public async Task Newest_reported_balance_is_authoritative_and_the_same_date_replaces()
    {
        var client = await app.LogInAsNewUserAsync();
        await CreateAsync(client, "Girokonto", Iban, 100, "2026-12-10");
        var id = (await GetOverviewAsync(client)).Accounts.Single().Id;

        Assert.Equal((100, new DateOnly(2026, 12, 10)), await AddAsync(50, "2026-12-01"));
        Assert.Equal((300, new DateOnly(2026, 12, 20)), await AddAsync(300, "2026-12-20"));
        Assert.Equal((299.99m, new DateOnly(2026, 12, 20)), await AddAsync(299.99m, "2026-12-20"));

        var invalid = await PostBalanceAsync(client, id, 1, "2999-01-01");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        async Task<(decimal, DateOnly)> AddAsync(decimal balance, string date)
        {
            (await PostBalanceAsync(client, id, balance, date)).EnsureSuccessStatusCode();
            var account = (await GetOverviewAsync(client)).Accounts.Single();
            return (account.Balance, account.BalanceDate);
        }
    }

    [Fact]
    public async Task Account_can_be_renamed()
    {
        var client = await app.LogInAsNewUserAsync();
        await CreateAsync(client, "Girokonto", Iban, 100, "2026-12-10");
        var id = (await GetOverviewAsync(client)).Accounts.Single().Id;

        Assert.Equal(HttpStatusCode.NoContent, (await RenameAsync(client, id, " Haushalt ")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await RenameAsync(client, id, " ")).StatusCode);

        Assert.Equal("Haushalt", (await GetOverviewAsync(client)).Accounts.Single().Name);
    }

    [Fact]
    public async Task User_cannot_read_or_change_another_users_account()
    {
        var owner = await app.LogInAsNewUserAsync();
        await CreateAsync(owner, "Girokonto", Iban, 100, "2026-12-10");
        var before = (await GetOverviewAsync(owner)).Accounts.Single();
        var other = await app.LogInAsNewUserAsync();

        var visible = await GetOverviewAsync(other);
        Assert.Empty(visible.Accounts);
        Assert.Equal(0, visible.Total);
        Assert.Equal(HttpStatusCode.NotFound, (await RenameAsync(other, before.Id, "Meins")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostBalanceAsync(other, before.Id, 1, "2026-12-10")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostBalanceAsync(other, before.Id, 1, "2026-12-11")).StatusCode);

        Assert.Equal(before, (await GetOverviewAsync(owner)).Accounts.Single());
    }

    [Fact]
    public async Task Balance_reported_while_the_account_is_deleted_is_saved_or_refused()
    {
        var client = await app.LogInAsNewUserAsync();
        // Repeated, because the outcome depends on which request comes first.
        for (var attempt = 0; attempt < 30; attempt++)
        {
            await CreateAsync(client, "Girokonto", Iban, 100, "2026-12-10");
            var id = (await GetOverviewAsync(client)).Accounts.Single().Id;

            var reports = Enumerable.Range(1, 9).Select(day => PostBalanceAsync(client, id, 1, $"2026-12-0{day}")).ToArray();
            var deletion = await client.DeleteAsync($"/api/accounts/{id}", _cancellationToken);

            Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);
            Assert.All(
                await Task.WhenAll(reports),
                response => Assert.True(response.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.NotFound, $"{response.StatusCode}"));
            Assert.Empty((await GetOverviewAsync(client)).Accounts);
        }
    }

    private Task<HttpResponseMessage> RenameAsync(HttpClient client, int id, string name) =>
        client.PutAsJsonAsync($"/api/accounts/{id}", new { Name = name }, _cancellationToken);

    private Task<HttpResponseMessage> PostBalanceAsync(HttpClient client, int id, decimal balance, string balanceDate) =>
        client.PostAsJsonAsync(
            $"/api/accounts/{id}/balances", new { Balance = balance, BalanceDate = balanceDate }, _cancellationToken);

    private async Task<Overview> GetOverviewAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<Overview>("/api/accounts", _cancellationToken))!;

    private async Task<HttpResponseMessage> PostAccountAsync(
        HttpClient client, string? name, string? iban, decimal? balance, string? balanceDate) =>
        await client.PostAsJsonAsync(
            "/api/accounts", new { Name = name, Iban = iban, Balance = balance, BalanceDate = balanceDate }, _cancellationToken);

    private async Task CreateAsync(HttpClient client, string name, string? iban, decimal balance, string balanceDate) =>
        (await PostAccountAsync(client, name, iban, balance, balanceDate)).EnsureSuccessStatusCode();
}
