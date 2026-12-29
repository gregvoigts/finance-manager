using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using static FinanceManager.Tests.TestApi;

namespace FinanceManager.Tests;

/// <summary>Creating, listing and changing accounts and reporting their balances.</summary>
/// <param name="app">The app under test.</param>
public class AccountTests(AppFixture app) : IClassFixture<AppFixture>
{
    private const string Iban = "DE02120300000000202051";

    private const string SecondIban = "DE75512108001245126199";
    private const string ThirdIban = "DE12500105170648489890";

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    /// <summary>An account in the overview.</summary>
    /// <param name="Id">The account's number.</param>
    /// <param name="Name">The account's name.</param>
    /// <param name="Ibans">The account's IBANs, empty without one.</param>
    /// <param name="Balance">The booked balance in euros.</param>
    /// <param name="BalanceDate">The date of the balance.</param>
    private record Account(int Id, string Name, string[] Ibans, decimal Balance, DateOnly BalanceDate);

    /// <summary>All accounts of the user.</summary>
    /// <param name="Accounts">The accounts.</param>
    /// <param name="Total">The sum of their balances in euros.</param>
    private record Overview(Account[] Accounts, decimal Total);

    /// <summary>The overview lists the accounts by name, each with a list of its normalized IBANs.</summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Overview_shows_each_account_and_the_total()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        Assert.Equal(0, (await GetOverviewAsync(client)).Total);

        await CreateAccountAsync(client, " Girokonto ", "de02 1203 0000 0000 2020 51", 200.55m, "2026-12-22");
        await CreateAccountAsync(client, "Bargeld", "", -0.10m, "2026-12-01");

        Overview overview = await GetOverviewAsync(client);
        Assert.Equal(200.45m, overview.Total);
        Assert.Collection(
            overview.Accounts,
            cash =>
            {
                Assert.Equal(("Bargeld", -0.10m), (cash.Name, cash.Balance));
                Assert.Empty(cash.Ibans);
            },
            giro =>
            {
                Assert.Equal(
                    ("Girokonto", 200.55m, new DateOnly(2026, 12, 22)), (giro.Name, giro.Balance, giro.BalanceDate));
                Assert.Equal([Iban], giro.Ibans);
            });
    }

    /// <summary>
    /// Simultaneous requests with the same IBAN, in any spelling, create only one account, because a statement must
    /// find exactly one account for its IBAN.
    /// </summary>
    [Fact]
    public async Task Only_one_of_many_simultaneous_accounts_with_the_same_iban_is_created()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        string[] spellings =
            [Iban, Iban.ToLowerInvariant(), "DE02 1203 0000 0000 2020 51", " de02\u00a01203 00000000202051 "];

        HttpResponseMessage[] responses = await Task.WhenAll(Enumerable.Range(0, 12).Select(i =>
            PostAccountAsync(client, $"Konto {i}", spellings[i % spellings.Length], 1, "2026-12-01")));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.NoContent);
        Assert.Equal(11, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Single((await GetOverviewAsync(client)).Accounts);

        // The IBAN is unique per user, not across users.
        await CreateAccountAsync(await app.LogInAsNewUserAsync(), "Gemeinschaftskonto", Iban, 1, "2026-12-01");
    }

    /// <summary>
    /// Invalid accounts are refused with a bad request and create nothing, so that the overview never shows an account
    /// with a wrong name, IBAN, balance or date.
    /// </summary>
    /// <param name="name">The name to create the account with.</param>
    /// <param name="iban">The IBAN to create the account with, or null.</param>
    /// <param name="balance">The first balance as text, or null.</param>
    /// <param name="date">The date of the first balance, or null.</param>
    [Theory]
    [InlineData(" ", Iban, "1", "2026-12-01")]
    [InlineData("Konto", "DE02", "1", "2026-12-01")]
    [InlineData("Konto", null, null, "2026-12-01")]
    [InlineData("Konto", null, "0.001", "2026-12-01")]
    [InlineData("Konto", null, "1", null)]
    [InlineData("Konto", null, "1", "2999-01-01")]
    public async Task Invalid_account_is_refused(string name, string? iban, string? balance, string? date)
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        decimal? amount = balance is null ? null : decimal.Parse(balance, CultureInfo.InvariantCulture);

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAccountAsync(client, name, iban, amount, date)).StatusCode);
        Assert.Empty((await GetOverviewAsync(client)).Accounts);
    }

    /// <summary>
    /// The balance of the newest date is the authoritative one, and a second balance for the same date replaces the
    /// first, so that a corrected balance takes effect.
    /// </summary>
    [Fact]
    public async Task Newest_reported_balance_is_authoritative_and_the_same_date_replaces()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await CreateAccountAsync(client, "Girokonto", Iban, 100, "2026-12-10");
        int id = (await GetOverviewAsync(client)).Accounts.Single().Id;

        Assert.Equal((100, new DateOnly(2026, 12, 10)), await AddAsync(50, "2026-12-01"));
        Assert.Equal((300, new DateOnly(2026, 12, 20)), await AddAsync(300, "2026-12-20"));
        Assert.Equal((299.99m, new DateOnly(2026, 12, 20)), await AddAsync(299.99m, "2026-12-20"));

        HttpResponseMessage invalid = await PostBalanceAsync(client, id, 1, "2999-01-01");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        // Reports a balance and returns the balance and date that the overview then shows.
        async Task<(decimal, DateOnly)> AddAsync(decimal balance, string date)
        {
            (await PostBalanceAsync(client, id, balance, date)).EnsureSuccessStatusCode();
            Account account = (await GetOverviewAsync(client)).Accounts.Single();
            return (account.Balance, account.BalanceDate);
        }
    }

    /// <summary>
    /// An account is renamed to its trimmed name, and a blank name is refused, so that every account can be told apart
    /// in the lists.
    /// </summary>
    [Fact]
    public async Task Account_can_be_renamed()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await CreateAccountAsync(client, "Girokonto", Iban, 100, "2026-12-10");
        int id = (await GetOverviewAsync(client)).Accounts.Single().Id;

        Assert.Equal(HttpStatusCode.NoContent, (await RenameAsync(client, id, " Haushalt ")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await RenameAsync(client, id, " ")).StatusCode);

        Assert.Equal("Haushalt", (await GetOverviewAsync(client)).Accounts.Single().Name);
    }

    /// <summary>IBANs can be added one after the other to an account without any, in any spelling.</summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Ibans_can_be_added_to_an_account_with_none_one_or_several()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await CreateAccountAsync(client, "Tagesgeld", null);
        int id = (await GetOverviewAsync(client)).Accounts.Single().Id;

        foreach (string typed in new[] { SecondIban, " de02 1203 0000 0000 2020 51 ", ThirdIban.ToLowerInvariant() })
        {
            Assert.Equal(HttpStatusCode.NoContent, (await PostIbanAsync(client, id, typed)).StatusCode);
        }

        Assert.Equal([SecondIban, Iban, ThirdIban], (await GetOverviewAsync(client)).Accounts.Single().Ibans);
    }

    /// <summary>
    /// An invalid IBAN, one that the user already has, and an account that the user does not have are refused.
    /// </summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Iban_that_cannot_be_added_is_refused_and_changes_nothing()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await CreateAccountAsync(client, "Girokonto", Iban);
        await CreateAccountAsync(client, "Tagesgeld", SecondIban);
        Account[] accounts = (await GetOverviewAsync(client)).Accounts;
        int id = accounts.Single(account => account.Name == "Tagesgeld").Id;

        foreach (string? invalid in new[] { null, " ", "DE02", Iban + "!" })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await PostIbanAsync(client, id, invalid)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Conflict, (await PostIbanAsync(client, id, Iban.ToLowerInvariant())).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PostIbanAsync(client, id, SecondIban)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostIbanAsync(client, int.MaxValue, ThirdIban)).StatusCode);
        HttpClient other = await app.LogInAsNewUserAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await PostIbanAsync(other, id, ThirdIban)).StatusCode);

        Assert.Equivalent(accounts, (await GetOverviewAsync(client)).Accounts, strict: true);
        // The IBAN is unique per user, not across users.
        await CreateAccountAsync(other, "Gemeinschaftskonto", null);
        int otherId = (await GetOverviewAsync(other)).Accounts.Single().Id;
        Assert.Equal(HttpStatusCode.NoContent, (await PostIbanAsync(other, otherId, Iban)).StatusCode);
    }

    /// <summary>Of simultaneous requests that add the same IBAN to different accounts, one succeeds.</summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Iban_added_many_times_simultaneously_is_added_once()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await CreateAccountAsync(client, "Girokonto", null);
        await CreateAccountAsync(client, "Tagesgeld", null);
        int[] ids = [.. (await GetOverviewAsync(client)).Accounts.Select(account => account.Id)];

        HttpResponseMessage[] responses = await Task.WhenAll(
            Enumerable.Range(0, 12).Select(request => PostIbanAsync(client, ids[request % 2], Iban)));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.NoContent);
        Assert.Equal(11, responses.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal([Iban], (await GetOverviewAsync(client)).Accounts.SelectMany(account => account.Ibans));
    }

    /// <summary>Every IBAN can be removed, the last one included, and then belongs to no account.</summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Removed_ibans_can_be_added_again_to_the_same_or_another_account()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await CreateAccountAsync(client, "Girokonto", Iban);
        await CreateAccountAsync(client, "Tagesgeld", SecondIban);
        int[] ids = [.. (await GetOverviewAsync(client)).Accounts.Select(account => account.Id)];
        Assert.Equal(HttpStatusCode.NoContent, (await PostIbanAsync(client, ids[0], ThirdIban)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await DeleteIbanAsync(client, ids[0], Iban)).StatusCode);
        await AssertIbansAsync([ThirdIban], [SecondIban]);
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteIbanAsync(client, ids[0], ThirdIban)).StatusCode);
        await AssertIbansAsync([], [SecondIban]);

        Assert.Equal(HttpStatusCode.NoContent, (await PostIbanAsync(client, ids[0], ThirdIban)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PostIbanAsync(client, ids[1], Iban)).StatusCode);
        await AssertIbansAsync([ThirdIban], [SecondIban, Iban]);

        // Checks the IBANs of "Girokonto" and then of "Tagesgeld".
        async Task AssertIbansAsync(string[] first, string[] second) =>
            Assert.Equal([first, second], (await GetOverviewAsync(client)).Accounts.Select(account => account.Ibans));
    }

    /// <summary>
    /// An IBAN that the account does not have cannot be removed, even if another account has it, nor can one of an
    /// account that the user does not have.
    /// </summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Iban_that_cannot_be_removed_is_refused_and_changes_nothing()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await CreateAccountAsync(client, "Girokonto", Iban);
        await CreateAccountAsync(client, "Tagesgeld", SecondIban);
        Account[] accounts = (await GetOverviewAsync(client)).Accounts;
        int id = accounts.Single(account => account.Name == "Girokonto").Id;
        HttpClient other = await app.LogInAsNewUserAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await DeleteIbanAsync(client, id, ThirdIban)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await DeleteIbanAsync(client, id, SecondIban)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await DeleteIbanAsync(client, int.MaxValue, Iban)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await DeleteIbanAsync(other, id, Iban)).StatusCode);

        Assert.Equivalent(accounts, (await GetOverviewAsync(client)).Accounts, strict: true);
    }

    /// <summary>Another user's account is neither listed nor changed, as if it did not exist.</summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task User_cannot_read_or_change_another_users_account()
    {
        HttpClient owner = await app.LogInAsNewUserAsync();
        await CreateAccountAsync(owner, "Girokonto", Iban, 100, "2026-12-10");
        Account before = (await GetOverviewAsync(owner)).Accounts.Single();
        HttpClient other = await app.LogInAsNewUserAsync();

        Overview visible = await GetOverviewAsync(other);
        Assert.Empty(visible.Accounts);
        Assert.Equal(0, visible.Total);
        Assert.Equal(HttpStatusCode.NotFound, (await RenameAsync(other, before.Id, "Meins")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostBalanceAsync(other, before.Id, 1, "2026-12-10")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostBalanceAsync(other, before.Id, 1, "2026-12-11")).StatusCode);

        Assert.Equivalent(before, (await GetOverviewAsync(owner)).Accounts.Single(), strict: true);
    }

    /// <summary>
    /// A balance reported while the account is being deleted is either saved before the deletion or refused after it,
    /// so that no balance is left behind for an account that is gone.
    /// </summary>
    [Fact]
    public async Task Balance_reported_while_the_account_is_deleted_is_saved_or_refused()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        // Repeated, because the outcome depends on which request comes first.
        for (int attempt = 0; attempt < 30; attempt++)
        {
            await CreateAccountAsync(client, "Girokonto", Iban, 100, "2026-12-10");
            int id = (await GetOverviewAsync(client)).Accounts.Single().Id;

            Task<HttpResponseMessage>[] reports = Enumerable.Range(1, 9)
                .Select(day => PostBalanceAsync(client, id, 1, $"2026-12-0{day}")).ToArray();
            HttpResponseMessage deletion = await client.DeleteAsync($"/api/accounts/{id}", _cancellationToken);

            Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);
            Assert.All(
                await Task.WhenAll(reports),
                response => Assert.True(
                    response.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.NotFound,
                    $"{response.StatusCode}"));
            Assert.Empty((await GetOverviewAsync(client)).Accounts);
        }
    }

    /// <summary>Renames an account.</summary>
    /// <param name="client">The client of the user.</param>
    /// <param name="id">The number of the account.</param>
    /// <param name="name">The new name.</param>
    /// <returns>The response of the rename.</returns>
    private Task<HttpResponseMessage> RenameAsync(HttpClient client, int id, string name) =>
        client.PutAsJsonAsync($"/api/accounts/{id}", new { Name = name }, _cancellationToken);

    /// <summary>Returns the overview of the accounts of the client's user.</summary>
    /// <param name="client">The client of the user.</param>
    /// <returns>The overview.</returns>
    private async Task<Overview> GetOverviewAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<Overview>("/api/accounts", _cancellationToken))!;
}
