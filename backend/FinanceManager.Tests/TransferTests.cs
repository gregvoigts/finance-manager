using System.Net;
using System.Net.Http.Json;
using static FinanceManager.Tests.TestApi;
using static FinanceManager.Tests.TestStatement;

namespace FinanceManager.Tests;

/// <summary>Transfers between the accounts "Giro" and "Sparen".</summary>
/// <param name="app">The app under test.</param>
public class TransferTests(AppFixture app) : IClassFixture<AppFixture>
{
    private const string Pending = "Vorgemerkt";
    private const string Booked = "Gebucht";
    private const string Savings = "DE75512108001245126199";
    private const string SecondGiro = "DE02100100100006820101";
    private const string Withdrawals = "DE12500105170648489890";

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    /// <summary>A movement that a newer statement dropped.</summary>
    /// <param name="Purpose">The purpose text.</param>
    private record Dropped(string Purpose);

    /// <summary>The answer of an import, with the fields that these tests check.</summary>
    /// <param name="New">The number of new movements.</param>
    /// <param name="AlreadyKnown">The number of rows that were already known.</param>
    /// <param name="NewlyBooked">The number of pending movements that were booked.</param>
    /// <param name="SkippedPending">The number of pending rows that an old statement skipped.</param>
    /// <param name="Transfers">The number of transfers that the import created or completed.</param>
    /// <param name="DroppedPending">The pending movements that were dropped.</param>
    private record Summary(
        int New, int AlreadyKnown, int NewlyBooked, int SkippedPending, int Transfers, Dropped[] DroppedPending)
    {
        /// <summary>The counts of the answer as a tuple, with the number of dropped movements last.</summary>
        public (int New, int Known, int Booked, int Skipped, int Transfers, int Dropped) Counts =>
            (New, AlreadyKnown, NewlyBooked, SkippedPending, Transfers, DroppedPending.Length);
    }

    /// <summary>An account in the overview.</summary>
    /// <param name="Id">The account's number.</param>
    /// <param name="Name">The account's name.</param>
    /// <param name="Balance">The booked balance in euros.</param>
    /// <param name="ProjectedBalance">The balance including the pending movements, in euros.</param>
    private record Account(int Id, string Name, decimal Balance, decimal ProjectedBalance);

    /// <summary>The overview of the accounts.</summary>
    /// <param name="Accounts">The accounts.</param>
    /// <param name="Total">The sum of the balances in euros.</param>
    /// <param name="ProjectedTotal">The sum of the projected balances in euros.</param>
    private record Overview(Account[] Accounts, decimal Total, decimal ProjectedTotal);

    /// <summary>An entry of the list as the API returns it.</summary>
    /// <param name="Id">The number of the transaction or transfer.</param>
    /// <param name="AccountName">The account from which the entry is seen.</param>
    /// <param name="TransferAccountName">The other account of a transfer, null for a transaction.</param>
    /// <param name="SenderName">The account a transfer's money leaves, null for a transaction.</param>
    /// <param name="RecipientName">The account a transfer's money reaches, null for a transaction.</param>
    /// <param name="BookingDate">The booking date on the account.</param>
    /// <param name="ValueDate">The value date on the account.</param>
    /// <param name="Counterparty">The counterparty as the statement names it.</param>
    /// <param name="Purpose">The purpose as the statement names it.</param>
    /// <param name="Amount">The amount in euros, negative when money leaves the account.</param>
    /// <param name="AmountHasSign">Whether the amount is shown with its sign.</param>
    /// <param name="Pending">Whether at least one side is pending.</param>
    /// <param name="HalfKnown">Whether the entry is a half-known transfer.</param>
    private record Entry(
        int Id, string AccountName, string? TransferAccountName, string? SenderName, string? RecipientName,
        DateOnly BookingDate, DateOnly ValueDate, string Counterparty, string Purpose, decimal Amount,
        bool AmountHasSign, bool Pending, bool HalfKnown);

    /// <summary>The answer of the transaction list.</summary>
    /// <param name="Transactions">The entries.</param>
    /// <param name="Total">The number of all matching entries.</param>
    private record EntryList(Entry[] Transactions, int Total);

    /// <summary>The answer of a refused request.</summary>
    /// <param name="Detail">The German message that explains the refusal.</param>
    private record Problem(string Detail);

    /// <summary>What deleting an account would remove or convert.</summary>
    /// <param name="Transactions">The number of transactions that would be deleted.</param>
    /// <param name="Transfers">The number of transfers that would become transactions of the other account.</param>
    private record Deletion(int Transactions, int Transfers);

    /// <summary>
    /// Whichever side is imported first, the second import completes one transfer, and repeating either import changes
    /// nothing, so that a transfer is never counted twice.
    /// </summary>
    /// <param name="senderFirst">Whether the statement of the sender is imported first.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Either_side_first_then_the_other_then_both_again_leaves_one_transfer(bool senderFirst)
    {
        HttpClient client = await CreateAccountsAsync();
        byte[] sender = Giro(ToSavings("10.12.26", "Sparrate"));
        byte[] recipient = Sparen(FromGiro("11.12.26", "Eingang Sparrate"));
        (byte[]? first, byte[]? second) = senderFirst ? (sender, recipient) : (recipient, sender);

        Assert.Equal((0, 0, 0, 0, 1, 0), (await ImportAsync(client, first)).Counts);
        int id = (await ListAsync(client)).Single().Id;
        Assert.Equal((0, 0, 0, 0, 1, 0), (await ImportAsync(client, second)).Counts);
        Assert.Equal((0, 1, 0, 0, 0, 0), (await ImportAsync(client, first)).Counts);
        Assert.Equal((0, 1, 0, 0, 0, 0), (await ImportAsync(client, second)).Counts);

        Assert.Equal(id, (await ListAsync(client)).Single().Id);
        Assert.Equal(
            ("Giro", "Sparen", new DateOnly(2026, 12, 10), "Sparrate", -100m),
            Describe(await SideAsync(client, "Giro")));
        Assert.Equal(
            ("Sparen", "Giro", new DateOnly(2026, 12, 11), "Eingang Sparrate", 100m),
            Describe(await SideAsync(client, "Sparen")));

        // Returns the fields of an entry that these tests compare.
        static (string, string?, DateOnly, string, decimal) Describe(Entry entry) =>
            (entry.AccountName, entry.TransferAccountName, entry.BookingDate, entry.Purpose, entry.Amount);
    }

    /// <summary>
    /// A half-known transfer counts toward both accounts with the dates of its known side, and each later statement of
    /// that side updates it, so that the balances stay right while the other account's statement is missing.
    /// </summary>
    [Fact]
    public async Task Half_known_transfer_counts_toward_both_accounts_and_follows_the_known_side()
    {
        HttpClient client = await CreateAccountsAsync();

        await ImportAsync(client, Giro(ToSavings("10.12.26", "alt", Pending)));
        await AssertStateAsync(client, giro: ("2026-12-10", true), savings: ("2026-12-10", true));
        await ImportAsync(client, Giro(ToSavings("11.12.26", "neu", Pending)));
        await AssertStateAsync(client, giro: ("2026-12-11", true), savings: ("2026-12-11", true));
        Assert.Equal("neu", (await SideAsync(client, "Sparen")).Purpose);
        // The unknown side was never in a statement of its account, so a statement without it does not drop it.
        Assert.Equal((0, 0, 0, 0, 0, 0), (await ImportAsync(client, Sparen())).Counts);
        await AssertStateAsync(client, giro: ("2026-12-11", true), savings: ("2026-12-11", true));

        Assert.Equal((0, 0, 1, 0, 0, 0), (await ImportAsync(client, Giro(ToSavings("14.12.26")))).Counts);
        await AssertStateAsync(client, giro: ("2026-12-14", false), savings: ("2026-12-14", false));

        // The same row with only the status changed is matched in step 1 and mirrored as well.
        await ImportAsync(client, Giro(ToSavings("14.12.26"), ToSavings("20.12.26", status: Pending)));
        await ImportAsync(client, Giro(ToSavings("14.12.26"), ToSavings("20.12.26")));
        Assert.All(await SidesAsync(client, "Sparen"), side => Assert.False(side.Pending));
        Assert.Equal(
            200, (await GetOverviewAsync(client)).Accounts.Single(account => account.Name == "Sparen").Balance);
    }

    /// <summary>
    /// Each side of a transfer is booked when its own statement shows it, and repeated imports change nothing, so that
    /// a booked side never waits for the other one.
    /// </summary>
    /// <param name="pendingFirst">Whether the pending side is imported first.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Sides_are_booked_independently_and_repeated_imports_change_nothing(bool pendingFirst)
    {
        HttpClient client = await CreateAccountsAsync();
        byte[] pending = Giro(ToSavings("10.12.26", "angekündigt", Pending));
        byte[] booked = Sparen(FromGiro("12.12.26", "Eingang"));
        foreach (byte[]? file in pendingFirst ? new[] { pending, booked } : [booked, pending])
        {
            Assert.Equal((0, 0, 0, 0, 1, 0), (await ImportAsync(client, file)).Counts);
        }

        for (int repetition = 0; repetition < 2; repetition++)
        {
            await AssertStateAsync(client, giro: ("2026-12-10", true), savings: ("2026-12-12", false));
            Assert.Equal((0, 1, 0, 0, 0, 0), (await ImportAsync(client, pending)).Counts);
            Assert.Equal((0, 1, 0, 0, 0, 0), (await ImportAsync(client, booked)).Counts);
        }

        // More than five days from the other side, which no longer matters once the transfer is complete.
        byte[] final = Giro(ToSavings("19.12.26", "gebucht"));
        Assert.Equal((0, 0, 1, 0, 0, 0), (await ImportAsync(client, final)).Counts);
        Assert.Equal((0, 1, 0, 0, 0, 0), (await ImportAsync(client, final)).Counts);
        Assert.Equal((0, 1, 0, 0, 0, 0), (await ImportAsync(client, booked)).Counts);
        await AssertStateAsync(client, giro: ("2026-12-19", false), savings: ("2026-12-12", false));
        Assert.Equal("Eingang", (await SideAsync(client, "Sparen")).Purpose);
    }

    /// <summary>
    /// Two sides of a transfer are merged only if their booking dates are at most five days apart, so that two
    /// unrelated movements of the same amount are not taken for one transfer.
    /// </summary>
    /// <param name="date">The booking date of the recipient's side.</param>
    /// <param name="transfers">The number of entries in the list afterwards.</param>
    [Theory]
    [InlineData("05.12.26", 1)]
    [InlineData("04.12.26", 2)]
    [InlineData("15.12.26", 1)]
    [InlineData("16.12.26", 2)]
    public async Task Sides_may_be_booked_at_most_five_days_apart(string date, int transfers)
    {
        HttpClient client = await CreateAccountsAsync();
        await ImportAsync(client, Giro(ToSavings("10.12.26")));

        Assert.Equal((0, 0, 0, 0, 1, 0), (await ImportAsync(client, Sparen(FromGiro(date)))).Counts);

        Assert.Equal(transfers, (await ListAsync(client)).Length);
    }

    /// <summary>
    /// Only a row with the same amount and the opposite direction completes a transfer, so that a transfer is never
    /// made up of unrelated movements.
    /// </summary>
    [Fact]
    public async Task Only_a_row_with_the_same_amount_and_opposite_direction_completes_a_transfer()
    {
        HttpClient client = await CreateAccountsAsync();
        await CreateAccountAsync(client, "Drittes", "DE12500105170648489890");
        await ImportAsync(client, Giro(ToSavings("10.12.26")));

        byte[] others = Sparen(
            FromGiro("10.12.26", amount: "100,01"),
            Row("10.12.26", Booked, "E", "E", "zurück", "Ausgang", "-100", iban: Iban),
            Row("10.12.26", Booked, "E", "E", "Drittes", "Eingang", "100", iban: "DE12500105170648489890"));

        Assert.Equal((0, 0, 0, 0, 3, 0), (await ImportAsync(client, others)).Counts);
        Assert.Equal(4, (await ListAsync(client)).Length);
    }

    /// <summary>
    /// Of two transfers of the same amount, each new row completes the nearest one, whether the rows come in one
    /// statement or in two, so that the order of the statements does not change which movements belong together.
    /// </summary>
    /// <param name="together">Whether both rows come in one statement.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Of_two_equal_transfers_the_nearest_is_completed_at_each_stage(bool together)
    {
        HttpClient client = await CreateAccountsAsync();
        byte[] sender = Giro(ToSavings("10.12.26", "erster"), ToSavings("13.12.26", "zweiter"));
        await ImportAsync(client, sender);
        Dictionary<string, int> ids = (await ListAsync(client)).ToDictionary(entry => entry.Purpose, entry => entry.Id);

        string first = FromGiro("11.12.26", "zu erster");
        string second = FromGiro("14.12.26", "zu zweiter");
        byte[][] files = together ? [Sparen(first, second)] : [Sparen(second), Sparen(second, first)];
        foreach (byte[] file in files)
        {
            await ImportAsync(client, file);
            Assert.Equal(0, (await ImportAsync(client, file)).Transfers);
            Assert.Equal((0, 2, 0, 0, 0, 0), (await ImportAsync(client, sender)).Counts);
            Assert.Equal(2, (await ListAsync(client)).Length);
        }

        Dictionary<string, int> completed =
            (await SidesAsync(client, "Sparen")).ToDictionary(entry => entry.Purpose, entry => entry.Id);
        Assert.Equal(ids.ToDictionary(entry => "zu " + entry.Key, entry => entry.Value), completed);
        Assert.Equal([-200m, 200m], (await GetOverviewAsync(client)).Accounts.Select(account => account.Balance));
    }

    /// <summary>
    /// A pending side that a newer statement no longer contains deletes its transfer only if the other side is unknown,
    /// so that a transfer which both statements have shown survives.
    /// </summary>
    [Fact]
    public async Task Dropped_side_deletes_the_transfer_only_if_the_other_side_is_unknown()
    {
        HttpClient client = await CreateAccountsAsync();
        await ImportAsync(client, Giro(ToSavings("10.12.26", "allein", Pending)));
        Summary alone = await ImportAsync(client, Giro());
        Assert.Equal("allein", Assert.Single(alone.DroppedPending).Purpose);
        Assert.Empty(await ListAsync(client));

        await ImportAsync(client, Giro(ToSavings("10.12.26", "Vormerkung", Pending)));
        await ImportAsync(client, Sparen(FromGiro("12.12.26", "Eingang")));
        // The transfer itself stays, so nothing is reported as deleted.
        Assert.Equal((0, 0, 0, 0, 0, 0), (await ImportAsync(client, Giro())).Counts);
        await AssertStateAsync(client, giro: ("2026-12-12", false), savings: ("2026-12-12", false));
        Assert.Equal("Eingang", (await SideAsync(client, "Giro")).Purpose);

        // The side is unknown again: it can be completed anew.
        Assert.Equal((0, 0, 0, 0, 1, 0), (await ImportAsync(client, Giro(ToSavings("13.12.26")))).Counts);
        await AssertStateAsync(client, giro: ("2026-12-13", false), savings: ("2026-12-12", false));
    }

    /// <summary>
    /// A transfer announced by both accounts follows the newer date of the second statement and is booked on both sides
    /// at once, so that one booked row completes it.
    /// </summary>
    [Fact]
    public async Task Side_dropped_from_a_transfer_of_two_pending_sides_follows_the_other_side()
    {
        HttpClient client = await CreateAccountsAsync();
        await ImportAsync(client, Giro(ToSavings("10.12.26", status: Pending)));
        await ImportAsync(client, Sparen(FromGiro("12.12.26", status: Pending)));
        await ImportAsync(client, Giro());
        await AssertStateAsync(client, giro: ("2026-12-12", true), savings: ("2026-12-12", true));

        await ImportAsync(client, Sparen(FromGiro("13.12.26")));
        await AssertStateAsync(client, giro: ("2026-12-13", false), savings: ("2026-12-13", false));
    }

    /// <summary>
    /// A row that is too late to replace an announcement still completes the other side's transfer if it is within five
    /// days of it, so that a late booking is not left as a separate transaction.
    /// </summary>
    [Fact]
    public async Task Row_too_late_for_its_pending_side_still_completes_the_transfer_of_the_other_side()
    {
        HttpClient client = await CreateAccountsAsync();
        await ImportAsync(client, Giro(ToSavings("07.12.26", status: Pending)));
        await ImportAsync(client, Sparen(FromGiro("12.12.26", status: Pending)));
        await ImportAsync(client, Sparen(FromGiro("14.12.26")));

        // 10 days is the limit for replacing the announcement; 5 days that for the recipient's booking.
        Assert.Equal((0, 0, 0, 0, 1, 0), (await ImportAsync(client, Giro(ToSavings("18.12.26")))).Counts);
        await AssertStateAsync(client, giro: ("2026-12-18", false), savings: ("2026-12-14", false));
    }

    /// <summary>
    /// An old statement skips its pending rows and completes transfers only with booked rows, so that it cannot bring
    /// back an announcement that has since been booked.
    /// </summary>
    [Fact]
    public async Task Old_statement_completes_transfers_only_with_booked_rows()
    {
        HttpClient client = await CreateAccountsAsync();
        await ImportAsync(client, CreateFor(Savings, "20.12.2026", "0"));
        await ImportAsync(client, Giro(ToSavings("10.12.26"), ToSavings("14.12.26", amount: "-50")));

        byte[] old = Sparen(FromGiro("11.12.26", status: Pending), FromGiro("15.12.26", amount: "50"));
        Assert.Equal((0, 0, 0, 1, 1, 0), (await ImportAsync(client, old)).Counts);

        Assert.Equal(
            [(new DateOnly(2026, 12, 15), 50m, false), (new DateOnly(2026, 12, 10), 100m, false)],
            (await SidesAsync(client, "Sparen")).Select(side => (side.BookingDate, side.Amount, side.Pending)));
        Assert.Equal(2, (await ListAsync(client)).Length);
    }

    /// <summary>
    /// A row that names the statement's own IBAN is a transaction, not a transfer, because an account cannot transfer
    /// to itself, so that a transfer always has two different accounts.
    /// </summary>
    [Fact]
    public async Task Row_with_the_statements_own_iban_is_a_transaction()
    {
        HttpClient client = await CreateAccountsAsync();

        byte[] file = Giro(Row("10.12.26", Booked, "E", "E", "Zinsen", "Eingang", "1", iban: Iban));
        Assert.Equal((1, 0, 0, 0, 0, 0), (await ImportAsync(client, file)).Counts);

        Assert.Null((await ListAsync(client)).Single().TransferAccountName);
    }

    /// <summary>
    /// Creating an account by hand converts the user's transactions that name its IBAN into transfers, but not those of
    /// other users, so that both statements show one transfer and other users keep their data.
    /// </summary>
    [Fact]
    public async Task Creating_an_account_by_hand_converts_its_old_transactions()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await CreateAccountAsync(client, "Giro", Iban);
        byte[] giro =
            Giro(ToSavings("10.12.26"), ToSavings("14.12.26", status: Pending), Out("10.12.26", "Kino", "-9"));
        Assert.Equal((3, 0, 0, 0, 0, 0), (await ImportAsync(client, giro)).Counts);
        HttpClient stranger = await app.LogInAsNewUserAsync();
        await ImportAsync(stranger, giro);

        await CreateAccountAsync(client, "Bargeld", null);
        Assert.All(await ListAsync(client), entry => Assert.Null(entry.TransferAccountName));
        await CreateAccountAsync(client, "Sparen", "de75 5121 0800 1245 1261 99");

        Account savings = (await GetOverviewAsync(client)).Accounts.Single(account => account.Name == "Sparen");
        Assert.Equal((100, 200), (savings.Balance, savings.ProjectedBalance));
        Assert.Equal(3, (await ListAsync(client)).Length);
        Assert.All(await ListAsync(stranger), entry => Assert.Null(entry.TransferAccountName));

        // The converted transfers behave like imported ones.
        Assert.Equal((0, 0, 0, 0, 1, 0), (await ImportAsync(client, Sparen(FromGiro("11.12.26")))).Counts);
        Assert.Equal((0, 3, 0, 0, 0, 0), (await ImportAsync(client, giro)).Counts);
        Assert.Equal(3, (await ListAsync(client)).Length);
    }

    /// <summary>
    /// An account that an import creates is set up before the rows are matched, so that its rows complete transfers
    /// with the transactions of the other accounts at once.
    /// </summary>
    [Fact]
    public async Task Creating_an_account_during_import_converts_before_its_rows_are_matched()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await ImportAsync(client, Giro(ToSavings("10.12.26")), "Giro");

        Summary summary = await ImportAsync(client, Sparen(FromGiro("11.12.26"), FromGiro("30.12.26")), "Sparen");

        Assert.Equal((0, 0, 0, 0, 2, 0), summary.Counts);
        Assert.Equal(2, (await ListAsync(client)).Length);
        Assert.Equal(
            [new DateOnly(2026, 12, 30), new DateOnly(2026, 12, 10)],
            (await SidesAsync(client, "Giro")).Select(side => side.BookingDate));
    }

    /// <summary>
    /// An account created while an import runs does not lose any transaction, so that the transfer is recorded
    /// whichever request comes first.
    /// </summary>
    [Fact]
    public async Task Account_created_by_hand_during_an_import_misses_no_transaction()
    {
        // Repeated, because the outcome depends on which request comes first.
        for (int attempt = 0; attempt < 20; attempt++)
        {
            HttpClient client = await app.LogInAsNewUserAsync();
            await CreateAccountAsync(client, "Giro", Iban);

            await Task.WhenAll(
                ImportAsync(client, Giro(ToSavings("10.12.26"))),
                CreateAccountAsync(client, "Sparen", Savings));

            Assert.Equal("Sparen", (await ListAsync(client)).Single().TransferAccountName);
        }
    }

    /// <summary>
    /// Adding an IBAN converts the transactions of the user's other accounts that name it, whoever categorized them,
    /// but not those of the account itself or of another user.
    /// </summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Adding_an_iban_converts_the_transactions_of_other_accounts_that_name_it()
    {
        HttpClient client = await CreateAccountsAsync();
        byte[] giro = Giro(
            ToSavings("08.12.26", "schon erkannt"),
            FromWithdrawals("10.12.26", "Entnahme"),
            FromWithdrawals("14.12.26", "bald", Pending),
            Out("10.12.26", "Kino", "-9", "Kino"));
        byte[] savings = Sparen(Row("12.12.26", Booked, "E", "E", "eigene", "Ausgang", "-7", iban: Withdrawals));
        Assert.Equal((3, 0, 0, 0, 1, 0), (await ImportAsync(client, giro)).Counts);
        Assert.Equal((1, 0, 0, 0, 0, 0), (await ImportAsync(client, savings)).Counts);
        int category = await CreateCategoryAsync(client, "Sonstiges");
        await CategorizeAsync(client, "Entnahme", category);
        await CategorizeAsync(client, "Kino", category);
        HttpClient stranger = await CreateAccountsAsync();
        await ImportAsync(stranger, giro);

        await AddIbanAsync(client, "Sparen", Withdrawals);

        Dictionary<string, Entry> entries = (await ListAsync(client)).ToDictionary(entry => entry.Purpose);
        Assert.Equal(5, entries.Count);
        Assert.Equal(("Sparen", "Giro"), (entries["Entnahme"].SenderName, entries["Entnahme"].RecipientName));
        Assert.Equal(("Sparen", "Giro"), (entries["bald"].SenderName, entries["bald"].RecipientName));
        Assert.Null(entries["Kino"].TransferAccountName);
        Assert.Null(entries["eigene"].TransferAccountName);
        Assert.Equal(["Kino"], (await ListAsync(client, $"?categoryId={category}")).Select(entry => entry.Purpose));
        // Giro: -100 + 100 - 9, then +100. Sparen: +100 - 100 - 7, then -100.
        Assert.Equal(
            [("Giro", -9, 91), ("Sparen", -7, -107)],
            (await GetOverviewAsync(client)).Accounts
                .Select(account => (account.Name, account.Balance, account.ProjectedBalance)));
        Assert.Equal(3, (await ListAsync(stranger)).Count(entry => entry.TransferAccountName is null));

        // The converted transfers behave like imported ones.
        Assert.Equal((0, 0, 0, 0, 1, 0), (await ImportAsync(client, Sparen(ToGiro("11.12.26")))).Counts);
        Assert.Equal((0, 4, 0, 0, 0, 0), (await ImportAsync(client, giro)).Counts);
        Assert.Equal((0, 1, 0, 0, 0, 0), (await ImportAsync(client, savings)).Counts);
        Assert.Equal(5, (await ListAsync(client)).Length);
    }

    /// <summary>
    /// Removing an IBAN reverts only the transfers that name it and that no statement of its account has shown.
    /// </summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Removing_an_iban_reverts_the_half_known_transfers_that_name_it()
    {
        HttpClient client = await CreateAccountsAsync();
        await AddIbanAsync(client, "Sparen", Withdrawals);
        byte[] giro = Giro(
            FromWithdrawals("05.12.26", "vollständig"),
            FromWithdrawals("20.12.26", "halb"),
            FromWithdrawals("28.12.26", "bald", Pending),
            ToSavings("12.12.26", "andere IBAN", amount: "-30"));
        byte[] savings = Sparen(
            ToGiro("06.12.26", "Ausgang"),
            Row("13.12.26", Booked, "E", "E", "nur Sparen", "Ausgang", "-7", iban: Iban));
        await ImportAsync(client, giro);
        await ImportAsync(client, savings);
        HttpClient stranger = await CreateAccountsAsync();
        await AddIbanAsync(stranger, "Sparen", Withdrawals);
        await ImportAsync(stranger, giro);

        await RemoveIbanAsync(client, "Sparen", Withdrawals);

        Entry[] entries = await ListAsync(client);
        Assert.Equal(5, entries.Length);
        Assert.Equal(
            [("bald", "Giro", 100), ("halb", "Giro", 100)],
            entries.Where(entry => entry.TransferAccountName is null)
                .Select(entry => (entry.Purpose, entry.AccountName, entry.Amount)));
        Assert.Equal(
            ["bald", "halb"], (await ListAsync(client, "?uncategorized=true")).Select(entry => entry.Purpose));
        // Giro: +100 + 100 - 30 + 7, then +100. Sparen: -100 + 30 - 7.
        Assert.Equal(
            [("Giro", 177, 277), ("Sparen", -77, -77)],
            (await GetOverviewAsync(client)).Accounts
                .Select(account => (account.Name, account.Balance, account.ProjectedBalance)));
        Assert.All(await ListAsync(stranger), entry => Assert.NotNull(entry.TransferAccountName));

        Assert.Equal((0, 4, 0, 0, 0, 0), (await ImportAsync(client, giro)).Counts);
        Assert.Equal((0, 2, 0, 0, 0, 0), (await ImportAsync(client, savings)).Counts);
        await AddIbanAsync(client, "Sparen", Withdrawals);
        Assert.Equal(5, (await ListAsync(client)).Length);
        Assert.All(await ListAsync(client), entry => Assert.NotNull(entry.TransferAccountName));
    }

    /// <summary>
    /// Without its last IBAN, an account keeps its movements but is neither recognized by its statement nor as the
    /// other side of a new transfer.
    /// </summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Account_whose_last_iban_was_removed_behaves_like_one_without()
    {
        HttpClient client = await CreateAccountsAsync();
        await ImportAsync(client, Giro(ToSavings("10.12.26")));
        await ImportAsync(client, Sparen(FromGiro("11.12.26"), In("12.12.26", "Bank", "1")));

        await RemoveIbanAsync(client, "Sparen", Savings);

        HttpResponseMessage unknown = await PostStatementAsync(client, Sparen());
        Assert.Contains(Savings, await unknown.Content.ReadAsStringAsync(_cancellationToken));
        Assert.Equal((1, 0, 0, 0, 0, 0), (await ImportAsync(client, Giro(ToSavings("20.12.26")))).Counts);
        Assert.Equal(3, (await ListAsync(client)).Length);
        Assert.Equal([-200m, 101m], (await GetOverviewAsync(client)).Accounts.Select(account => account.Balance));
    }

    /// <summary>
    /// A half-known transfer with an account that has no IBAN is not completed by a row without one, which says nothing
    /// about where the money comes from.
    /// </summary>
    /// <param name="deleted">Whether the account without an IBAN is deleted before the import.</param>
    /// <returns>A task that ends with the test.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Row_without_an_iban_does_not_complete_a_transfer_with_an_account_without_one(bool deleted)
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await CreateAccountAsync(client, "Giro", Iban);
        await CreateAccountAsync(client, "Sparen", Withdrawals);
        await ImportAsync(client, Giro(ToSavings("10.12.26", "Sparrate")));
        await RemoveIbanAsync(client, "Giro", Iban);
        await AddIbanAsync(client, "Sparen", Savings);
        if (deleted)
        {
            await DeleteAsync(client, "Giro");
        }

        Summary summary = await ImportAsync(
            client, Sparen(Row("11.12.26", Booked, "Bank", "E", "Bonus", "Eingang", "100", iban: "")));

        Assert.Equal((1, 0, 0, 0, 0, 0), summary.Counts);
        Assert.Equal(["Bonus", "Sparrate"], (await SidesAsync(client, "Sparen")).Select(entry => entry.Purpose));
    }

    /// <summary>
    /// A transfer merged by hand whose pending side was dropped is completed by a row without an IBAN if the dropped
    /// one had none either.
    /// </summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Row_without_an_iban_completes_a_merged_transfer_whose_row_had_none()
    {
        HttpClient client = await CreateAccountsAsync();
        await ImportAsync(client, Giro(
            Row("20.12.26", Pending, "E", "Tagesgeld", "angekündigt", "Ausgang", "-100", iban: "")));
        await ImportAsync(client, Sparen(In("20.12.26", "Erika", "100", "Eingang")));
        await MergeAllAsync(client);
        await ImportAsync(client, Giro());

        Summary summary = await ImportAsync(
            client, Giro(Row("22.12.26", Booked, "E", "Tagesgeld", "gebucht", "Ausgang", "-100", iban: "")));

        Assert.Equal((0, 0, 0, 0, 1, 0), summary.Counts);
        await AssertStateAsync(client, giro: ("2026-12-22", false), savings: ("2026-12-20", false));
    }

    /// <summary>
    /// Checks that adding an IBAN merges a movement that both statements have shown if the dates are at most five days
    /// apart, and that the user can still merge it otherwise.
    /// </summary>
    /// <param name="date">The booking date on "Sparen". On "Giro" it is December 10.</param>
    /// <param name="merged">Whether the two entries become one.</param>
    /// <returns>A task that ends with the test.</returns>
    [Theory]
    [InlineData("05.12.26", true)]
    [InlineData("15.12.26", true)]
    [InlineData("04.12.26", false)]
    [InlineData("16.12.26", false)]
    public async Task Adding_an_iban_merges_a_movement_that_exists_twice_at_most_five_days_apart(
        string date, bool merged)
    {
        HttpClient client = await CreateAccountsAsync();
        byte[] giro = Giro(FromWithdrawals("10.12.26", "Entnahme"));
        byte[] savings = Sparen(ToGiro(date, "Ausgang"));
        await ImportAsync(client, giro);
        await ImportAsync(client, savings);
        Assert.Equal(2, (await ListAsync(client)).Length);

        await AddIbanAsync(client, "Sparen", Withdrawals);

        if (!merged)
        {
            Entry[] entries = await ListAsync(client);
            Assert.Equal(2, entries.Length);
            Assert.All(entries, entry => Assert.True(entry.HalfKnown));
            await MergeAllAsync(client);
        }

        for (int repetition = 0; repetition < 2; repetition++)
        {
            Assert.False(Assert.Single(await ListAsync(client)).HalfKnown);
            Entry giroSide = await SideAsync(client, "Giro");
            Assert.Equal(
                ("Entnahme", new DateOnly(2026, 12, 10), 100m),
                (giroSide.Purpose, giroSide.BookingDate, giroSide.Amount));
            Entry savingsSide = await SideAsync(client, "Sparen");
            Assert.Equal(
                ("Ausgang", DateOnly.ParseExact(date, "dd.MM.yy"), -100m),
                (savingsSide.Purpose, savingsSide.BookingDate, savingsSide.Amount));
            Overview overview = await GetOverviewAsync(client);
            Assert.Equal([100, -100], overview.Accounts.Select(account => account.Balance));
            Assert.Equal((0, 1, 0, 0, 0, 0), (await ImportAsync(client, giro)).Counts);
            Assert.Equal((0, 1, 0, 0, 0, 0), (await ImportAsync(client, savings)).Counts);
        }
    }

    /// <summary>
    /// Checks that the nearest dates of all possible pairs win, whatever the order of the entries, and that each entry
    /// is used once.
    /// </summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Adding_an_iban_merges_the_nearest_dates_first_and_uses_each_entry_once()
    {
        HttpClient client = await CreateAccountsAsync();
        // In the order of the rows, December 10 or 16 would take the partner that is nearer to another entry.
        await ImportAsync(client, Giro(FromWithdrawals("10.12.26", "G10"), FromWithdrawals("13.12.26", "G13")));
        await ImportAsync(client, Sparen(ToGiro("16.12.26", "S16"), ToGiro("14.12.26", "S14")));

        await AddIbanAsync(client, "Sparen", Withdrawals);

        Entry[] giro = await SidesAsync(client, "Giro");
        Entry[] savings = await SidesAsync(client, "Sparen");
        Assert.Equal(3, giro.Length);
        int complete = Assert.Single(giro, entry => !entry.HalfKnown).Id;
        Assert.Equal("G13", giro.Single(entry => entry.Id == complete).Purpose);
        Assert.Equal("S14", savings.Single(entry => entry.Id == complete).Purpose);
    }

    /// <summary>
    /// Checks that a converted transaction is not merged with a half-known transfer of another amount, direction or
    /// account, and that two half-known transfers that the new IBAN does not concern stay separate.
    /// </summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Adding_an_iban_merges_nothing_that_differs_or_does_not_name_it()
    {
        const string Depot = "DE44500105175407324931";
        HttpClient client = await CreateAccountsAsync();
        await CreateAccountAsync(client, "Depot", Depot);
        // At first six days apart, then only four, which an import does not reconsider.
        await ImportAsync(client, Giro(ToSavings("20.12.26", "alt", Pending, "-30")));
        await ImportAsync(
            client,
            Sparen(
                FromGiro("26.12.26", "neu", amount: "30"),
                FromGiro("10.12.26", "andere Richtung"),
                Row("10.12.26", Booked, "E", "E", "anderer Betrag", "Ausgang", "-50", iban: Iban),
                ToGiro("10.12.26", "anderes Konto", Depot)));
        await ImportAsync(
            client, Giro(ToSavings("22.12.26", "alt", amount: "-30"), FromWithdrawals("10.12.26", "Entnahme")));

        await AddIbanAsync(client, "Sparen", Withdrawals);

        Entry[] entries = await ListAsync(client);
        Assert.Equal(6, entries.Length);
        Assert.All(entries, entry => Assert.True(entry.HalfKnown));
    }

    /// <summary>
    /// Checks that a merged transfer of a booked and a pending side counts toward each account by its own status, and
    /// that the pending side can still be booked.
    /// </summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Adding_an_iban_keeps_the_status_of_each_merged_side()
    {
        HttpClient client = await CreateAccountsAsync();
        await ImportAsync(client, Giro(FromWithdrawals("10.12.26", status: Pending)));
        await ImportAsync(client, Sparen(ToGiro("11.12.26")));

        await AddIbanAsync(client, "Sparen", Withdrawals);

        Assert.True(Assert.Single(await ListAsync(client)).Pending);
        Assert.Equal(
            [(0, 100), (-100, -100)],
            (await GetOverviewAsync(client)).Accounts.Select(account => (account.Balance, account.ProjectedBalance)));
        Assert.Equal((0, 0, 1, 0, 0, 0), (await ImportAsync(client, Giro(FromWithdrawals("12.12.26")))).Counts);
        Assert.False(Assert.Single(await ListAsync(client)).Pending);
    }

    /// <summary>
    /// Checks that a transaction left over from a deleted account is not merged, because no statement of its own
    /// account has shown it.
    /// </summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Adding_the_iban_of_a_deleted_account_merges_nothing_no_statement_vouches_for()
    {
        HttpClient client = await CreateAccountsAsync();
        await CreateAccountAsync(client, "Entnahmen", Withdrawals);
        await ImportAsync(
            client,
            CreateForPeriod("01.12.2026 - 31.12.2026", Withdrawals, "01.12.2026", "0", ToGiro("10.12.26")));
        await DeleteAsync(client, "Entnahmen");
        await ImportAsync(client, Sparen(ToGiro("10.12.26")));

        await AddIbanAsync(client, "Sparen", Withdrawals);

        Assert.Equal(2, (await ListAsync(client)).Length);
    }

    /// <summary>Whichever comes first, the import or the new IBAN, the row ends up as a transfer.</summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Iban_added_during_an_import_misses_no_transaction()
    {
        // Repeated, because the outcome depends on which request comes first.
        for (int attempt = 0; attempt < 20; attempt++)
        {
            HttpClient client = await CreateAccountsAsync();

            await Task.WhenAll(
                ImportAsync(client, Giro(FromWithdrawals("10.12.26"))),
                AddIbanAsync(client, "Sparen", Withdrawals));

            Assert.Equal("Sparen", (await SideAsync(client, "Giro")).TransferAccountName);
        }
    }

    /// <summary>
    /// If deposits and withdrawals name different IBANs of both accounts, the order of the imports does not matter.
    /// </summary>
    /// <param name="giroFirst">Whether the statement of "Giro" is imported first.</param>
    /// <param name="heading">The IBAN of "Sparen" that its statement names as its own.</param>
    /// <returns>A task that ends with the test.</returns>
    [Theory]
    [InlineData(true, Savings)]
    [InlineData(true, Withdrawals)]
    [InlineData(false, Savings)]
    [InlineData(false, Withdrawals)]
    public async Task Sides_that_name_different_ibans_of_an_account_become_one_transfer(bool giroFirst, string heading)
    {
        HttpClient client = await CreateAccountsAsync();
        await AddIbanAsync(client, "Sparen", Withdrawals);
        await AddIbanAsync(client, "Giro", SecondGiro);
        byte[] giro = Giro(ToSavings("10.12.26", "Einzahlung"), FromWithdrawals("15.12.26", "Entnahme"));
        byte[] savings = CreateForPeriod("01.12.2026 - 31.12.2026", heading, "01.12.2026", "0",
            FromGiro("11.12.26", "zu Einzahlung"), ToGiro("14.12.26", "zu Entnahme", SecondGiro));
        byte[][] files = giroFirst ? [giro, savings] : [savings, giro];

        Assert.Equal((0, 0, 0, 0, 2, 0), (await ImportAsync(client, files[0])).Counts);
        Assert.Equal((0, 0, 0, 0, 2, 0), (await ImportAsync(client, files[1])).Counts);
        Assert.Equal((0, 2, 0, 0, 0, 0), (await ImportAsync(client, files[0])).Counts);
        Assert.Equal((0, 2, 0, 0, 0, 0), (await ImportAsync(client, files[1])).Counts);

        Entry[] entries = await ListAsync(client);
        Assert.Equal(2, entries.Length);
        Assert.All(entries, entry => Assert.False(entry.HalfKnown));
        Assert.Equal(
            ["Entnahme", "Einzahlung"], (await SidesAsync(client, "Giro")).Select(entry => entry.Purpose));
        Assert.Equal(
            ["zu Entnahme", "zu Einzahlung"], (await SidesAsync(client, "Sparen")).Select(entry => entry.Purpose));
        Assert.Equal([0m, 0m], (await GetOverviewAsync(client)).Accounts.Select(account => account.Balance));
    }

    /// <summary>
    /// The nearest date decides, not whether a row names the IBAN that the half-known transfer remembers.
    /// </summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Nearest_transfer_is_completed_whichever_iban_the_row_names()
    {
        HttpClient client = await CreateAccountsAsync();
        await AddIbanAsync(client, "Giro", SecondGiro);
        await ImportAsync(client, Giro(ToSavings("10.12.26")));
        int id = (await ListAsync(client)).Single().Id;

        // Only the first row names the IBAN that the transfer remembers.
        Summary summary = await ImportAsync(client, Sparen(
            FromGiro("13.12.26", "fern"),
            Row("11.12.26", Booked, "E", "E", "nah", "Eingang", "100", iban: SecondGiro)));

        Assert.Equal((0, 0, 0, 0, 2, 0), summary.Counts);
        Dictionary<string, int> ids =
            (await SidesAsync(client, "Sparen")).ToDictionary(entry => entry.Purpose, entry => entry.Id);
        Assert.Equal(2, ids.Count);
        Assert.Equal(id, ids["nah"]);
    }

    /// <summary>
    /// A half-known transfer remembers an IBAN that has since moved to an account outside the transfer, or to the
    /// statement's own account. A row that names it is not the other side of that transfer.
    /// </summary>
    /// <param name="newOwner">The account that the IBAN moves to.</param>
    /// <param name="transfers">How many new transfers the row creates. Without one, it is a transaction.</param>
    /// <returns>A task that ends with the test.</returns>
    [Theory]
    [InlineData("Depot", 1)]
    [InlineData("Sparen", 0)]
    public async Task Remembered_iban_that_moved_does_not_complete_the_transfer(string newOwner, int transfers)
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await CreateAccountAsync(client, "Giro", Withdrawals);
        await AddIbanAsync(client, "Giro", Iban);
        await CreateAccountAsync(client, "Sparen", Savings);
        await CreateAccountAsync(client, "Depot", null);
        await ImportAsync(client, Giro(ToSavings("10.12.26", "Sparrate")));
        await RemoveIbanAsync(client, "Giro", Withdrawals);
        await AddIbanAsync(client, newOwner, Withdrawals);

        Summary summary = await ImportAsync(
            client, Sparen(Row("11.12.26", Booked, "E", "E", "anderes", "Eingang", "100", iban: Withdrawals)));

        Assert.Equal((1 - transfers, 0, 0, 0, transfers, 0), summary.Counts);
        Dictionary<string, Entry> entries =
            (await SidesAsync(client, "Sparen")).ToDictionary(entry => entry.Purpose);
        Assert.Equal(2, entries.Count);
        Assert.True(entries["Sparrate"].HalfKnown);
        Assert.Equal(transfers == 0 ? null : newOwner, entries["anderes"].TransferAccountName);

        // The real other side still completes the transfer.
        Assert.Equal((0, 0, 0, 0, 1, 0), (await ImportAsync(client, Sparen(FromGiro("12.12.26")))).Counts);
    }

    /// <summary>
    /// A transfer that became complete when the IBAN was added stays one when the IBAN is removed, and later imports
    /// still know both rows.
    /// </summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Removing_an_iban_keeps_the_transfer_that_adding_it_completed()
    {
        HttpClient client = await CreateAccountsAsync();
        byte[] giro = Giro(FromWithdrawals("10.12.26"));
        byte[] savings = Sparen(ToGiro("11.12.26"));
        await ImportAsync(client, giro);
        await ImportAsync(client, savings);
        await AddIbanAsync(client, "Sparen", Withdrawals);
        int id = Assert.Single(await ListAsync(client)).Id;

        await RemoveIbanAsync(client, "Sparen", Withdrawals);

        Assert.Equal((0, 1, 0, 0, 0, 0), (await ImportAsync(client, giro)).Counts);
        Assert.Equal((0, 1, 0, 0, 0, 0), (await ImportAsync(client, savings)).Counts);
        Entry entry = Assert.Single(await ListAsync(client));
        Assert.Equal((id, false), (entry.Id, entry.HalfKnown));
        Assert.Equal(("Sparen", "Giro"), (entry.SenderName, entry.RecipientName));
        Assert.Equal([100, -100], (await GetOverviewAsync(client)).Accounts.Select(account => account.Balance));
    }

    /// <summary>
    /// While an IBAN is missing, the other statement creates a transfer of its own. Adding the IBAN again merges it
    /// with the transaction.
    /// </summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Adding_a_removed_iban_again_merges_what_was_imported_in_between()
    {
        HttpClient client = await CreateAccountsAsync();
        await AddIbanAsync(client, "Sparen", Withdrawals);
        await ImportAsync(client, Giro(FromWithdrawals("10.12.26")));
        await RemoveIbanAsync(client, "Sparen", Withdrawals);
        Assert.Equal((0, 0, 0, 0, 1, 0), (await ImportAsync(client, Sparen(ToGiro("11.12.26")))).Counts);
        Assert.Equal(2, (await ListAsync(client)).Length);

        await AddIbanAsync(client, "Sparen", Withdrawals);

        Assert.False(Assert.Single(await ListAsync(client)).HalfKnown);
        Assert.Equal([100, -100], (await GetOverviewAsync(client)).Accounts.Select(account => account.Balance));
    }

    /// <summary>
    /// A transfer is found through either of its sides and is listed once, from the side that the filters leave in the
    /// list, so that it is neither lost nor shown twice.
    /// </summary>
    [Fact]
    public async Task List_finds_a_transfer_through_either_side_and_shows_it_once()
    {
        HttpClient client = await CreateAccountsAsync();
        await ImportAsync(client, Giro(ToSavings("10.12.26", "Rate", Pending)));
        await ImportAsync(client, Sparen(FromGiro("12.12.26", "Eingang")));
        var giro = new DateOnly(2026, 12, 10);
        var savings = new DateOnly(2026, 12, 12);

        Assert.Equal((giro, -100), await FindAsync(""));
        Assert.Equal((giro, -100), await FindAsync("?search=rate"));
        Assert.Equal((giro, -100), await FindAsync("?search=eingang"));
        Assert.Equal((giro, -100), await FindAsync("?search=sparen"));
        Assert.Equal((giro, -100), await FindAsync("?pending=true"));
        Assert.Equal((giro, -100), await FindAsync("?to=2026-12-11"));
        // Only the recipient's side is in the period, so that one is shown.
        Assert.Equal((savings, 100), await FindAsync("?from=2026-12-11"));
        Assert.Equal((savings, 100), await FindAsync("?from=2026-12-11&search=rate"));
        Assert.Empty(await ListAsync(client, "?from=2026-12-13"));
        Assert.Empty(await ListAsync(client, "?search=kino"));

        Assert.Equal((savings, 100), Describe(await SidesAsync(client, "Sparen")));
        Assert.Empty(await SidesAsync(client, "Sparen", "&pending=true"));
        Assert.Empty(await SidesAsync(client, "Sparen", "&to=2026-12-11"));

        // Returns the booking date and amount of the only entry that the query string matches.
        async Task<(DateOnly, decimal)> FindAsync(string query) => Describe(await ListAsync(client, query));

        // Returns the booking date and amount of the only entry.
        static (DateOnly, decimal) Describe(Entry[] entries) => (entries.Single().BookingDate, entries.Single().Amount);
    }

    /// <summary>
    /// Checks the names and the sign without an account filter, with either account, with both, and with one of them
    /// beside an account that has no part in the transfer.
    /// </summary>
    /// <returns>A task that completes when the test has finished.</returns>
    [Fact]
    public async Task Transfer_names_the_sender_first_and_has_a_sign_only_if_one_of_its_accounts_is_selected()
    {
        HttpClient client = await CreateAccountsAsync();
        await CreateAccountAsync(client, "Drittes", null);
        await ImportAsync(client, Giro(ToSavings("10.12.26")));
        await ImportAsync(client, Sparen(FromGiro("12.12.26")));
        int giro = await GetIdAsync(client, "Giro");
        int savings = await GetIdAsync(client, "Sparen");
        int third = await GetIdAsync(client, "Drittes");

        await AssertShownAsync("", -100, false);
        // Only the recipient's side is in the period.
        await AssertShownAsync("?from=2026-12-11", 100, false);
        await AssertShownAsync($"?accountId={giro}", -100, true);
        await AssertShownAsync($"?accountId={savings}", 100, true);
        await AssertShownAsync($"?accountId={giro}&accountId={savings}", -100, false);
        await AssertShownAsync($"?accountId={savings}&accountId={third}", 100, true);

        // Checks that a filter finds only the transfer, and how its amount is shown.
        async Task AssertShownAsync(string query, decimal amount, bool hasSign)
        {
            Entry entry = Assert.Single(await ListAsync(client, query));
            Assert.Equal(
                ("Giro", "Sparen", amount, hasSign),
                (entry.SenderName, entry.RecipientName, entry.Amount, entry.AmountHasSign));
        }
    }

    /// <summary>
    /// Checks that a transfer is found by what its row is called, and as before by the names, purposes and IBANs of
    /// both sides, while a transaction is not found by a transfer's name.
    /// </summary>
    /// <param name="search">The text to search for.</param>
    /// <returns>A task that completes when the test has finished.</returns>
    [Theory]
    [InlineData("Umbuchung")]
    [InlineData(" umbuch")]
    [InlineData("giro")]
    [InlineData("sparen")]
    [InlineData("rate")]
    [InlineData("eingang")]
    [InlineData(Iban)]
    [InlineData(Savings)]
    public async Task Search_finds_a_transfer_by_its_name_and_by_both_sides(string search)
    {
        HttpClient client = await CreateAccountsAsync();
        await ImportAsync(client, Giro(ToSavings("10.12.26", "Rate"), Out("10.12.26", "Kino", "-9")));
        await ImportAsync(client, Sparen(FromGiro("12.12.26", "Eingang")));

        Entry entry = Assert.Single(await ListAsync(client, $"?search={Uri.EscapeDataString(search)}"));

        Assert.Equal("Giro", entry.SenderName);
    }

    /// <summary>Checks that the fields for transfers do not change how a transaction is shown.</summary>
    /// <returns>A task that completes when the test has finished.</returns>
    [Fact]
    public async Task Transaction_has_a_sign_but_neither_sender_nor_recipient()
    {
        HttpClient client = await CreateAccountsAsync();
        await ImportAsync(client, Giro(Out("10.12.26", "Kino", "-9")));

        Entry entry = Assert.Single(await ListAsync(client));

        Assert.Equal(
            (null, null, -9, true), (entry.SenderName, entry.RecipientName, entry.Amount, entry.AmountHasSign));
    }

    /// <summary>
    /// Each row of a statement is counted once in the summary, whether it is new, known, booked or part of a transfer,
    /// so that the import report adds up to the rows of the file.
    /// </summary>
    [Fact]
    public async Task Summary_counts_every_row_once()
    {
        HttpClient client = await CreateAccountsAsync();
        await ImportAsync(client, Giro(
            ToSavings("10.12.26"), Out("10.12.26", "Kino", "-9", status: Pending), Out("10.12.26", "Hotel", "-50")));

        Summary summary = await ImportAsync(client, Giro(
            ToSavings("10.12.26"), Out("11.12.26", "Kino", "-9"), Out("10.12.26", "Hotel", "-50"),
            ToSavings("20.12.26"), Out("20.12.26", "Bäckerei", "-2")));

        Assert.Equal((1, 2, 1, 0, 1, 0), summary.Counts);
    }

    /// <summary>
    /// Deleting an account deletes its transactions and changes no balance of another account, so that a transfer to it
    /// becomes a transaction there with its money still counted.
    /// </summary>
    [Fact]
    public async Task Deleting_an_account_deletes_its_transactions_and_changes_no_other_balance()
    {
        HttpClient client = await CreateAccountsAsync();
        await ImportAsync(client, Giro(
            ToSavings("10.12.26", "beidseitig"), ToSavings("20.12.26", "nur Giro", amount: "-50"),
            ToSavings("22.12.26", "vorgemerkt", Pending, "-7"),
            Out("10.12.26", "Kino", "-9"), Out("22.12.26", "Hotel", "-30", status: Pending)));
        await ImportAsync(client, Sparen(
            FromGiro("12.12.26", "Eingang"), FromGiro("28.12.26", "nur Sparen", amount: "3"),
            In("15.12.26", "Bank", "1")));
        string[] dates =
            ["2025-12-31", "2026-12-01", "2026-12-11", "2026-12-12", "2026-12-15", "2026-12-20", "2026-12-28"];
        List<(decimal, decimal)> before = await SavingsBalancesAsync();

        Assert.Equal(new Deletion(Transactions: 2, Transfers: 4), await GetDeletionAsync(client, "Giro"));
        await DeleteAsync(client, "Giro");

        Assert.Equal(before, await SavingsBalancesAsync());
        Assert.Equal("Sparen", Assert.Single((await GetOverviewAsync(client)).Accounts).Name);
        Entry[] entries = await ListAsync(client);
        Assert.Equal(
            [
                ("nur Sparen", 3, false), ("vorgemerkt", 7, true), ("nur Giro", 50, false), ("Bank", 1, false),
                ("Eingang", 100, false)
            ],
            entries.Select(entry =>
                (entry.Counterparty == "Bank" ? "Bank" : entry.Purpose, entry.Amount, entry.Pending)));
        Assert.All(entries, entry => Assert.Equal(("Sparen", null), (entry.AccountName, entry.TransferAccountName)));

        // Returns the balance of Sparen on each date of the test, and the current one last.
        async Task<List<(decimal, decimal)>> SavingsBalancesAsync()
        {
            var balances = new List<(decimal, decimal)>();
            foreach (string? query in dates.Select(date => "?date=" + date).Append(""))
            {
                Account savings =
                    (await GetOverviewAsync(client, query)).Accounts.Single(account => account.Name == "Sparen");
                balances.Add((savings.Balance, savings.ProjectedBalance));
            }

            return balances;
        }
    }

    /// <summary>
    /// A user cannot see or delete another user's account, which answers as if it did not exist, so that accounts stay
    /// private.
    /// </summary>
    [Fact]
    public async Task User_cannot_delete_the_account_of_another()
    {
        HttpClient client = await CreateAccountsAsync();
        await ImportAsync(client, Giro(ToSavings("10.12.26"), Out("10.12.26", "Kino", "-9")));
        int id = await GetIdAsync(client, "Giro");
        HttpClient stranger = await app.LogInAsNewUserAsync();

        Assert.Equal(
            HttpStatusCode.NotFound,
            (await stranger.GetAsync($"/api/accounts/{id}/deletion", _cancellationToken)).StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await stranger.DeleteAsync($"/api/accounts/{id}", _cancellationToken)).StatusCode);

        Assert.Equal(2, (await GetOverviewAsync(client)).Accounts.Length);
        Assert.Equal(2, (await ListAsync(client)).Length);
    }

    /// <summary>
    /// A movement that only a deleted account had shown is completed by the next statement that shows it, if the dates
    /// are close enough, so that deleting an account does not leave a half-known transfer behind.
    /// </summary>
    [Fact]
    public async Task Statement_completes_the_movement_that_only_the_deleted_account_had_shown()
    {
        HttpClient client = await CreateAccountsAsync();
        await ImportAsync(client, Giro(ToSavings("10.12.26", "nah"), ToSavings("20.12.26", "zu weit")));
        await DeleteAsync(client, "Giro");
        int id = (await ListAsync(client)).Single(entry => entry.Purpose == "nah").Id;

        // The first row is 5 days away from the first movement; the second is 6 days away from the other one.
        byte[] file = Sparen(FromGiro("15.12.26", "Eingang"), FromGiro("26.12.26", "neu"));
        Assert.Equal((1, 1, 0, 0, 0, 0), (await ImportAsync(client, file)).Counts);
        Assert.Equal((0, 2, 0, 0, 0, 0), (await ImportAsync(client, file)).Counts);

        Entry[] entries = await ListAsync(client);
        Assert.Equal(["neu", "zu weit", "Eingang"], entries.Select(entry => entry.Purpose));
        Assert.Equal((id, new DateOnly(2026, 12, 15)), (entries[2].Id, entries[2].BookingDate));
        Assert.All(entries, entry => Assert.Null(entry.TransferAccountName));
    }

    /// <summary>
    /// Creating an account again with the same IBAN restores the transfer that the deletion left behind, whichever
    /// statement comes first, so that deleting and recreating an account loses nothing.
    /// </summary>
    /// <param name="giroFirst">Whether the statement of "Giro" is imported first.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Creating_the_deleted_account_again_restores_the_transfer(bool giroFirst)
    {
        HttpClient client = await CreateAccountsAsync();
        byte[] giro = Giro(ToSavings("10.12.26", "Rate"));
        byte[] savings = Sparen(FromGiro("12.12.26", "Eingang"));
        await ImportAsync(client, giro);
        await DeleteAsync(client, "Giro");
        await CreateAccountAsync(client, "Giro", Iban);

        // No statement of either existing account has shown the transfer now.
        await AssertStateAsync(client, giro: ("2026-12-10", false), savings: ("2026-12-10", false));
        byte[][] files = giroFirst ? new[] { giro, savings } : [savings, giro];
        Assert.Equal((0, 0, 0, 0, 1, 0), (await ImportAsync(client, files[0])).Counts);
        Assert.Equal((0, 0, 0, 0, 1, 0), (await ImportAsync(client, files[1])).Counts);
        Assert.Equal((0, 1, 0, 0, 0, 0), (await ImportAsync(client, files[0])).Counts);
        Assert.Equal((0, 1, 0, 0, 0, 0), (await ImportAsync(client, files[1])).Counts);

        await AssertStateAsync(client, giro: ("2026-12-10", false), savings: ("2026-12-12", false));
        Assert.Equal("Rate", (await SideAsync(client, "Giro")).Purpose);
        Assert.Equal("Eingang", (await SideAsync(client, "Sparen")).Purpose);
    }

    /// <summary>
    /// A pending movement that no statement vouches for is dropped once a statement covers its period, so that
    /// withdrawn announcements do not stay in the list forever.
    /// </summary>
    /// <param name="recreated">Whether the account is created again after the deletion.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Pending_movement_no_statement_vouches_for_is_completed_or_dropped(bool recreated)
    {
        HttpClient client = await CreateAccountsAsync();
        await ImportAsync(client, Giro(
            ToSavings("10.12.26", "erscheint", Pending), ToSavings("11.12.26", "erscheint nie", Pending, "-50")));
        await DeleteAsync(client, "Giro");
        if (recreated)
        {
            await CreateAccountAsync(client, "Giro", Iban);
        }

        // A statement that does not cover the booking date says nothing about the movement.
        await ImportAsync(client, CreateForPeriod("01.11.2026 - 30.11.2026", Savings, "30.11.2026", "0"));
        Assert.Equal(2, (await ListAsync(client)).Length);

        byte[] file = Sparen(FromGiro("12.12.26", "Eingang"));
        Summary summary = await ImportAsync(client, file);
        Assert.Equal((0, recreated ? 0 : 1, 0, 0, recreated ? 1 : 0, 1), summary.Counts);
        Assert.Equal("erscheint nie", Assert.Single(summary.DroppedPending).Purpose);
        Assert.Equal((0, 1, 0, 0, 0, 0), (await ImportAsync(client, file)).Counts);
        Entry entry = await SideAsync(client, "Sparen");
        Assert.Equal(("Eingang", 100, false), (entry.Purpose, entry.Amount, entry.Pending));
    }

    /// <summary>
    /// Merged transactions keep the values of their own statements, so that later imports still recognize their rows
    /// and add nothing.
    /// </summary>
    /// <param name="senderFirst">Whether the sender's entry is given first to the merge.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Merged_transactions_keep_their_own_sides_and_are_known_to_later_imports(bool senderFirst)
    {
        HttpClient client = await CreateAccountsAsync();
        // Neither row names the other account's IBAN, and the dates are far apart.
        byte[] giro = Giro(Out("02.12.26", "Tagesgeld", "-100", "Rate"));
        byte[] savings = Sparen(In("28.12.26", "Erika", "100", "Eingang"));
        await ImportAsync(client, giro);
        await ImportAsync(client, savings);
        int[] ids = (await ListAsync(client)).OrderBy(entry => entry.Amount).Select(entry => entry.Id).ToArray();

        (await MergeAsync(client, senderFirst ? ids : [ids[1], ids[0]])).EnsureSuccessStatusCode();

        for (int repetition = 0; repetition < 2; repetition++)
        {
            await AssertStateAsync(client, giro: ("2026-12-02", false), savings: ("2026-12-28", false));
            (Entry? giroSide, Entry? savingsSide) =
                (await SideAsync(client, "Giro"), await SideAsync(client, "Sparen"));
            Assert.Equal(("Rate", "Sparen"), (giroSide.Purpose, giroSide.TransferAccountName));
            Assert.Equal(("Eingang", "Giro"), (savingsSide.Purpose, savingsSide.TransferAccountName));
            Assert.Equal((0, 1, 0, 0, 0, 0), (await ImportAsync(client, giro)).Counts);
            Assert.Equal((0, 1, 0, 0, 0, 0), (await ImportAsync(client, savings)).Counts);
        }
    }

    /// <summary>
    /// Merging two half-known transfers counts the movement once in the balances and keeps the rows known to later
    /// imports, so that the merge does not change the money.
    /// </summary>
    /// <param name="senderFirst">Whether the sender's entry is given first to the merge.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Merged_half_known_transfers_count_once_and_are_known_to_later_imports(bool senderFirst)
    {
        HttpClient client = await CreateAccountsAsync();
        byte[] giro = Giro(ToSavings("02.12.26", "Rate"));
        byte[] savings = Sparen(FromGiro("28.12.26", "Eingang"));
        await ImportAsync(client, giro);
        await ImportAsync(client, savings);
        Assert.Equal([-200m, 200m], (await GetOverviewAsync(client)).Accounts.Select(account => account.Balance));
        Entry[] entries = await ListAsync(client);
        Assert.All(entries, entry => Assert.True(entry.HalfKnown));
        int[] ids = entries.OrderBy(entry => entry.BookingDate).Select(entry => entry.Id).ToArray();

        (await MergeAsync(client, senderFirst ? ids : [ids[1], ids[0]])).EnsureSuccessStatusCode();

        for (int repetition = 0; repetition < 2; repetition++)
        {
            await AssertStateAsync(client, giro: ("2026-12-02", false), savings: ("2026-12-28", false));
            Assert.Equal(
                ("Rate", false),
                ((await SideAsync(client, "Giro")).Purpose, (await SideAsync(client, "Giro")).HalfKnown));
            Assert.Equal("Eingang", (await SideAsync(client, "Sparen")).Purpose);
            Assert.Equal((0, 1, 0, 0, 0, 0), (await ImportAsync(client, giro)).Counts);
            Assert.Equal((0, 1, 0, 0, 0, 0), (await ImportAsync(client, savings)).Counts);
        }
    }

    /// <summary>
    /// Entries that do not belong together, because of a different amount, direction, account or completeness, are not
    /// merged, and the user is told the reason, so that a merge never changes money silently.
    /// </summary>
    [Fact]
    public async Task Entries_that_do_not_belong_together_are_not_merged_and_the_reason_is_given()
    {
        const string third = "DE12500105170648489890";
        HttpClient client = await CreateAccountsAsync();
        await CreateAccountAsync(client, "Drittes", third);
        await ImportAsync(client, Giro(
            Out("10.12.26", "Laden", "-100", "giro -100"), Out("10.12.26", "Laden", "-50", "giro -50"),
            In("10.12.26", "Laden", "100", "giro 100"),
            ToSavings("01.12.26", "von Giro 1", amount: "-30"), ToSavings("02.12.26", "von Giro 2", amount: "-30"),
            ToSavings("03.12.26", "von Giro 40", amount: "-40"), ToSavings("14.12.26", "vollständig", amount: "-30")));
        await ImportAsync(client, Sparen(
            In("10.12.26", "Laden", "100", "sparen 100"), Out("10.12.26", "Laden", "-100", "sparen -100"),
            FromGiro("14.12.26", "vollständig", amount: "30"), FromGiro("28.12.26", "an Sparen", amount: "30"),
            Row("28.12.26", Booked, "E", "E", "zurück an Giro", "Ausgang", "-30", iban: Iban)));
        await ImportAsync(client, CreateForPeriod("01.12.2026 - 31.12.2026", third, "01.12.2026", "0",
            Row("28.12.26", Booked, "E", "E", "an Drittes", "Eingang", "30", iban: Iban)));
        Entry[] before = await ListAsync(client);
        Overview overview = await GetOverviewAsync(client);
        Dictionary<string, int> ids = before.ToDictionary(entry => entry.Purpose, entry => entry.Id);

        await AssertRefusedAsync("Beträge", "giro -50", "sparen 100");
        await AssertRefusedAsync("Richtung", "giro -100", "sparen -100");
        await AssertRefusedAsync("desselben Kontos", "giro -100", "giro 100");
        await AssertRefusedAsync("Umsatz und eine Umbuchung", "sparen 100", "von Giro 1");
        await AssertRefusedAsync("Beträge", "von Giro 40", "an Sparen");
        await AssertRefusedAsync("Richtung", "von Giro 1", "zurück an Giro");
        await AssertRefusedAsync("dieselben Konten", "von Giro 1", "an Drittes");
        await AssertRefusedAsync("ergänzen sich nicht", "von Giro 1", "von Giro 2");
        await AssertRefusedAsync("vollständig", "vollständig", "an Sparen");
        await AssertProblemAsync(HttpStatusCode.BadRequest, "genau zwei", ids["giro -100"], ids["giro -100"]);
        await AssertProblemAsync(HttpStatusCode.BadRequest, "genau zwei", ids["giro -100"]);
        await AssertProblemAsync(HttpStatusCode.BadRequest, "genau zwei", [.. ids.Values.Take(3)]);
        await AssertProblemAsync(HttpStatusCode.NotFound, "nicht mehr", ids["giro -100"], int.MaxValue);

        Assert.Equal(before, await ListAsync(client));
        Assert.Equal(overview.Accounts, (await GetOverviewAsync(client)).Accounts);

        // Checks that a merge is refused for the reason, in either order of the two entries.
        async Task AssertRefusedAsync(string reason, string first, string second)
        {
            await AssertProblemAsync(HttpStatusCode.Conflict, reason, ids[first], ids[second]);
            await AssertProblemAsync(HttpStatusCode.Conflict, reason, ids[second], ids[first]);
        }

        // Checks the status and the German message of a merge of the selected entries.
        async Task AssertProblemAsync(HttpStatusCode status, string reason, params int[] selected)
        {
            HttpResponseMessage response = await MergeAsync(client, selected);
            Assert.Equal(status, response.StatusCode);
            Assert.Contains(reason, (await response.Content.ReadFromJsonAsync<Problem>(_cancellationToken))!.Detail);
        }
    }

    /// <summary>
    /// A pending side that was merged is booked by a later statement that shows it, so that a merged transfer does not
    /// stay pending forever.
    /// </summary>
    [Fact]
    public async Task Merged_pending_side_is_booked_by_a_later_statement()
    {
        HttpClient client = await CreateAccountsAsync();
        await ImportAsync(client, Giro(Out("02.12.26", "Tagesgeld", "-100", "angekündigt", Pending)));
        byte[] savings = Sparen(In("28.12.26", "Erika", "100", "Eingang"));
        await ImportAsync(client, savings);
        await MergeAllAsync(client);
        await AssertStateAsync(client, giro: ("2026-12-02", true), savings: ("2026-12-28", false));

        byte[] booked = Giro(Out("05.12.26", "Tagesgeld", "-100", "gebucht"));
        Assert.Equal((0, 0, 1, 0, 0, 0), (await ImportAsync(client, booked)).Counts);
        Assert.Equal((0, 1, 0, 0, 0, 0), (await ImportAsync(client, booked)).Counts);
        Assert.Equal((0, 1, 0, 0, 0, 0), (await ImportAsync(client, savings)).Counts);
        await AssertStateAsync(client, giro: ("2026-12-05", false), savings: ("2026-12-28", false));
    }

    /// <summary>
    /// A merged pending side that a later statement drops is completed anew by a booked row, so that the transfer is
    /// never lost.
    /// </summary>
    /// <param name="otherSideChanges">Whether the statement of the other account shows a different date.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Merged_pending_side_that_was_dropped_is_completed_anew(bool otherSideChanges)
    {
        HttpClient client = await CreateAccountsAsync();
        await ImportAsync(client, Giro(Out("20.12.26", "Tagesgeld", "-100", "angekündigt", Pending)));
        await ImportAsync(client, Sparen(In("20.12.26", "Erika", "100", "Eingang", Pending)));
        await MergeAllAsync(client);

        Assert.Equal((0, 0, 0, 0, 0, 0), (await ImportAsync(client, Giro())).Counts);
        await AssertStateAsync(client, giro: ("2026-12-20", true), savings: ("2026-12-20", true));
        byte[] savings = Sparen(In(otherSideChanges ? "21.12.26" : "20.12.26", "Erika", "100", "Eingang"));
        await ImportAsync(client, savings);

        // The rows still do not name the other account's IBAN. Adding the money again could not be undone by merging.
        byte[] booked = Giro(Out("22.12.26", "Tagesgeld", "-100", "gebucht"));
        Assert.Equal((0, 0, 0, 0, 1, 0), (await ImportAsync(client, booked)).Counts);
        Assert.Equal((0, 1, 0, 0, 0, 0), (await ImportAsync(client, booked)).Counts);
        Assert.Equal((0, 1, 0, 0, 0, 0), (await ImportAsync(client, savings)).Counts);
        await AssertStateAsync(
            client, giro: ("2026-12-22", false), savings: (otherSideChanges ? "2026-12-21" : "2026-12-20", false));
    }

    /// <summary>
    /// A transaction left over from a deleted account is merged only after its own account's statement has shown it, so
    /// that a merge needs a statement that vouches for the money.
    /// </summary>
    [Fact]
    public async Task Transaction_left_over_from_a_deleted_account_is_merged_only_after_its_own_statement_showed_it()
    {
        HttpClient client = await CreateAccountsAsync();
        await CreateAccountAsync(client, "Drittes", "DE12500105170648489890");
        await ImportAsync(client, Giro(ToSavings("10.12.26")));
        await DeleteAsync(client, "Giro");
        byte[] third = CreateForPeriod(
            "01.12.2026 - 31.12.2026", "DE12500105170648489890", "01.12.2026", "0",
            Out("28.12.26", "Tagesgeld", "-100", status: Pending));
        await ImportAsync(client, third);
        int[] ids = (await ListAsync(client)).Select(entry => entry.Id).ToArray();

        HttpResponseMessage refused = await MergeAsync(client, ids);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("Umsatzliste", (await refused.Content.ReadFromJsonAsync<Problem>(_cancellationToken))!.Detail);
        Assert.Equal(2, (await ListAsync(client)).Length);

        byte[] savings = Sparen(FromGiro("11.12.26", "Eingang"));
        Assert.Equal((0, 1, 0, 0, 0, 0), (await ImportAsync(client, savings)).Counts);
        (await MergeAsync(client, ids)).EnsureSuccessStatusCode();
        Assert.Equal((0, 1, 0, 0, 0, 0), (await ImportAsync(client, savings)).Counts);
        Assert.Equal((0, 1, 0, 0, 0, 0), (await ImportAsync(client, third)).Counts);
        Assert.Equal([(0, -100), (100, 100)],
            (await GetOverviewAsync(client)).Accounts.Select(account => (account.Balance, account.ProjectedBalance)));
    }

    /// <summary>
    /// A transfer that no statement of its own account has shown is not merged with a complete one, so that a merge
    /// cannot invent a transfer.
    /// </summary>
    [Fact]
    public async Task Transfer_no_statement_vouches_for_is_not_merged()
    {
        HttpClient client = await CreateAccountsAsync();
        await ImportAsync(client, Giro(ToSavings("02.12.26")));
        await DeleteAsync(client, "Giro");
        await CreateAccountAsync(client, "Giro", Iban);
        // One complete transfer and one that only the sender knows.
        await ImportAsync(client, Giro(ToSavings("15.12.26", "vollständig"), ToSavings("28.12.26", "Giro")));
        await ImportAsync(client, Sparen(FromGiro("15.12.26", "vollständig")));
        Entry[] entries = await ListAsync(client);
        int unknown = entries.Single(entry => entry.BookingDate == new DateOnly(2026, 12, 2)).Id;

        foreach (Entry? other in entries.Where(entry => entry.Id != unknown))
        {
            Assert.Equal(HttpStatusCode.Conflict, (await MergeAsync(client, unknown, other.Id)).StatusCode);
        }

        Assert.Equal(entries, await ListAsync(client));
    }

    /// <summary>
    /// Checks that the list accepts several accounts, leaves out the others and lists a transfer between two selected
    /// accounts once, seen from the sender.
    /// </summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task List_is_filtered_by_several_accounts_and_shows_a_transfer_between_them_once()
    {
        HttpClient client = await CreateAccountsAsync();
        await ImportAsync(client, Giro(ToSavings("10.12.26", "Sparrate"), Out("11.12.26", "Kino", "-9", "Film")));
        await ImportAsync(client, Sparen(FromGiro("10.12.26", "Eingang"), In("12.12.26", "Bank", "3", "Zinsen")));
        await ImportAsync(
            client,
            CreateFor("DE44500105175407324931", "20.12.2026", "0", In("13.12.26", "Bank", "5", "Bonus")),
            "Depot");
        int giro = await GetIdAsync(client, "Giro");
        int savings = await GetIdAsync(client, "Sparen");
        int depot = await GetIdAsync(client, "Depot");

        Assert.Equal(["Zinsen", "Film", "Sparrate"], await PurposesAsync(giro, savings));
        Assert.Equal(["Bonus", "Zinsen", "Eingang"], await PurposesAsync(savings, depot));
        Assert.Equal(["Bonus", "Zinsen", "Film", "Sparrate"], await PurposesAsync());

        // Lists the purposes of the entries of some accounts.
        async Task<string[]> PurposesAsync(params int[] accountIds)
        {
            string query = "?" + string.Join('&', accountIds.Select(id => $"accountId={id}"));
            return [.. (await ListAsync(client, query)).Select(entry => entry.Purpose)];
        }
    }

    /// <summary>
    /// Merging two entries removes the categories of both, because a transfer has no category, so that the merged
    /// transfer is not counted as categorized.
    /// </summary>
    [Fact]
    public async Task Merging_removes_the_categories_of_both_transactions()
    {
        HttpClient client = await CreateAccountsAsync();
        await ImportAsync(client, Giro(Out("10.12.26", "Tagesgeld", "-100")));
        await ImportAsync(client, Sparen(In("10.12.26", "Erika", "100")));
        int category = await CreateCategoryAsync(client, "Sparrate");
        foreach (Entry entry in await ListAsync(client))
        {
            (await PutCategoryAsync(client, entry.Id, category)).EnsureSuccessStatusCode();
        }

        await MergeAllAsync(client);

        Assert.Empty(await ListAsync(client, $"?categoryId={category}"));
        Assert.Empty(await ListAsync(client, "?uncategorized=true"));
        Assert.Single(await ListAsync(client));
    }

    /// <summary>
    /// A user cannot merge the entries of another user, and an anonymous request is refused, so that the entries of
    /// each user stay apart.
    /// </summary>
    [Fact]
    public async Task User_cannot_merge_the_entries_of_another()
    {
        HttpClient[] clients = new[] { await CreateAccountsAsync(), await CreateAccountsAsync() };
        var ids = new List<int[]>();
        foreach (HttpClient? client in clients)
        {
            await ImportAsync(client, Giro(Out("10.12.26", "Tagesgeld", "-100")));
            await ImportAsync(client, Sparen(In("10.12.26", "Erika", "100")));
            ids.Add([.. (await ListAsync(client)).OrderBy(entry => entry.Amount).Select(entry => entry.Id)]);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await MergeAsync(clients[1], ids[0])).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await MergeAsync(clients[1], ids[0][0], ids[1][1])).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await MergeAsync(app.CreateClient(), ids[0])).StatusCode);

        Assert.Equal(2, (await ListAsync(clients[0])).Length);
        Assert.Equal(2, (await ListAsync(clients[1])).Length);
    }

    /// <summary>Simultaneous merges and imports neither lose nor duplicate money, so that the balances stay right
    /// whichever request comes first.</summary>
    [Fact]
    public async Task Simultaneous_merges_and_imports_neither_lose_nor_duplicate_money()
    {
        // Repeated, because the outcome depends on which request comes first.
        for (int attempt = 0; attempt < 10; attempt++)
        {
            HttpClient client = await CreateAccountsAsync();
            byte[] giro = Giro(Out("10.12.26", "Tagesgeld", "-100", status: Pending));
            byte[] savings = Sparen(In("10.12.26", "Erika", "100", "eins"), In("10.12.26", "Erika", "100", "zwei"));
            await ImportAsync(client, giro);
            await ImportAsync(client, savings);
            Entry[] entries = await ListAsync(client);
            int sender = entries.Single(entry => entry.Amount < 0).Id;
            int[] recipients = entries.Where(entry => entry.Amount > 0).Select(entry => entry.Id).ToArray();

            Task<HttpResponseMessage>[] merges = new[]
            {
                MergeAsync(client, sender, recipients[0]),
                MergeAsync(client, recipients[1], sender)
            };
            Task<Summary>[] imports = new[]
            {
                ImportAsync(client, Giro(Out("11.12.26", "Tagesgeld", "-100"))),
                ImportAsync(client, savings)
            };
            await Task.WhenAll(imports);
            HttpStatusCode[] statuses = (await Task.WhenAll(merges)).Select(response => response.StatusCode).ToArray();

            Assert.Single(statuses, HttpStatusCode.NoContent);
            Assert.Single(statuses, status => status is HttpStatusCode.NotFound or HttpStatusCode.Conflict);
            Assert.Equal(2, (await ListAsync(client)).Length);
            Assert.Equal(
                [(-100, -100), (200, 200)],
                (await GetOverviewAsync(client)).Accounts
                    .Select(account => (account.Balance, account.ProjectedBalance)));
        }
    }

    /// <summary>
    /// Checks the only transfer of 100 from "Giro" to "Sparen": each side's date, the status, and all balances.
    /// </summary>
    /// <param name="client">The user's client.</param>
    /// <param name="giro">The expected booking date and pending state of the Giro side.</param>
    /// <param name="savings">The expected booking date and pending state of the Sparen side.</param>
    private async Task AssertStateAsync(
        HttpClient client, (string Date, bool Pending) giro, (string Date, bool Pending) savings)
    {
        Assert.Single(await ListAsync(client));
        (Entry? giroSide, Entry? savingsSide) = (await SideAsync(client, "Giro"), await SideAsync(client, "Sparen"));
        // The list marks the transfer as pending from both sides; the balances tell which side is.
        bool pending = giro.Pending || savings.Pending;
        Assert.Equal(
            (DateOnly.Parse(giro.Date), -100, pending), (giroSide.BookingDate, giroSide.Amount, giroSide.Pending));
        Assert.Equal((giroSide.BookingDate, savingsSide.BookingDate), (giroSide.ValueDate, savingsSide.ValueDate));
        Assert.Equal(
            (DateOnly.Parse(savings.Date), 100, pending),
            (savingsSide.BookingDate, savingsSide.Amount, savingsSide.Pending));

        Overview overview = await GetOverviewAsync(client);
        (int giroBalance, int savingsBalance) = (giro.Pending ? 0 : -100, savings.Pending ? 0 : 100);
        Assert.Equal(
            [(giroBalance, -100), (savingsBalance, 100)],
            overview.Accounts.Select(a => (a.Balance, a.ProjectedBalance)));
        Assert.Equal((giroBalance + savingsBalance, 0), (overview.Total, overview.ProjectedTotal));
    }

    /// <summary>Returns a row of Giro's statement that moves money to the Sparen account.</summary>
    /// <param name="date">The booking and value date.</param>
    /// <param name="purpose">The purpose.</param>
    /// <param name="status">Whether the row is pending or booked.</param>
    /// <param name="amount">The amount in euros, as text.</param>
    /// <returns>The row in the bank's CSV format.</returns>
    private static string ToSavings(
        string date, string purpose = "Sparen", string status = Booked, string amount = "-100") =>
        Row(date, status, "Erika Beispiel", "Erika Beispiel", purpose, "Ausgang", amount, iban: Savings);

    /// <summary>Returns a row of Sparen's statement that moves money from Giro.</summary>
    /// <param name="date">The booking and value date.</param>
    /// <param name="purpose">The purpose.</param>
    /// <param name="status">Whether the row is pending or booked.</param>
    /// <param name="amount">The amount in euros, as text.</param>
    /// <returns>The row in the bank's CSV format.</returns>
    private static string FromGiro(
        string date, string purpose = "Sparen", string status = Booked, string amount = "100") =>
        Row(date, status, "Erika Beispiel", "Erika Beispiel", purpose, "Eingang", amount, iban: Iban);

    /// <summary>Builds a row of Giro's statement for money that comes from the second IBAN of "Sparen".</summary>
    /// <param name="date">The booking and value date.</param>
    /// <param name="purpose">The purpose.</param>
    /// <param name="status">Whether the row is pending or booked.</param>
    /// <returns>The row, with an amount of 100.</returns>
    private static string FromWithdrawals(string date, string purpose = "Entnahme", string status = Booked) =>
        Row(date, status, "Erika Beispiel", "Erika Beispiel", purpose, "Eingang", "100", iban: Withdrawals);

    /// <summary>Builds a row of a statement of "Sparen" for money that goes to "Giro".</summary>
    /// <param name="date">The booking and value date.</param>
    /// <param name="purpose">The purpose.</param>
    /// <param name="iban">The IBAN of "Giro" that the row names.</param>
    /// <returns>The booked row, with an amount of -100.</returns>
    private static string ToGiro(string date, string purpose = "Ausgang", string iban = Iban) =>
        Row(date, Booked, "Erika Beispiel", "Erika Beispiel", purpose, "Ausgang", "-100", iban: iban);

    /// <summary>The balance of 0 is older than the rows, so that all of them change the account's balance.</summary>
    /// <param name="rows">The rows of the statement.</param>
    /// <returns>The statement as the bank's CSV file.</returns>
    private static byte[] Giro(params string[] rows) =>
        CreateForPeriod("01.12.2026 - 31.12.2026", Iban, "01.12.2026", "0", rows);

    /// <summary>Creates a statement of the Sparen account, with a balance of zero at the start of December.</summary>
    /// <param name="rows">The rows of the statement.</param>
    /// <returns>The statement as the bank's CSV file.</returns>
    private static byte[] Sparen(params string[] rows) =>
        CreateForPeriod("01.12.2026 - 31.12.2026", Savings, "01.12.2026", "0", rows);

    /// <summary>Logs in a new user and creates the Giro and Sparen accounts with their IBANs.</summary>
    /// <returns>The client of the new user.</returns>
    private async Task<HttpClient> CreateAccountsAsync()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await CreateAccountAsync(client, "Giro", Iban);
        await CreateAccountAsync(client, "Sparen", Savings);
        return client;
    }

    /// <summary>Merges the only two entries.</summary>
    /// <param name="client">The user's client.</param>
    private async Task MergeAllAsync(HttpClient client) =>
        (await MergeAsync(client, [.. (await ListAsync(client)).Select(entry => entry.Id)])).EnsureSuccessStatusCode();

    /// <summary>Merges the given entries.</summary>
    /// <param name="client">The user's client.</param>
    /// <param name="ids">The ids of the entries.</param>
    /// <returns>The response of the merge.</returns>
    private Task<HttpResponseMessage> MergeAsync(HttpClient client, params int[] ids) =>
        client.PostAsJsonAsync("/api/transactions/merge", new { Ids = ids }, _cancellationToken);

    /// <summary>Returns the id of the named account.</summary>
    /// <param name="client">The user's client.</param>
    /// <param name="accountName">The name of the account.</param>
    /// <returns>The id of the account.</returns>
    private async Task<int> GetIdAsync(HttpClient client, string accountName) =>
        (await GetOverviewAsync(client)).Accounts.Single(account => account.Name == accountName).Id;

    /// <summary>Adds an IBAN to an account.</summary>
    /// <param name="client">The user's client.</param>
    /// <param name="accountName">The name of the account.</param>
    /// <param name="iban">The IBAN.</param>
    /// <returns>A task that fails if the IBAN is refused.</returns>
    private async Task AddIbanAsync(HttpClient client, string accountName, string iban) =>
        (await PostIbanAsync(client, await GetIdAsync(client, accountName), iban)).EnsureSuccessStatusCode();

    /// <summary>Removes an IBAN from an account.</summary>
    /// <param name="client">The user's client.</param>
    /// <param name="accountName">The name of the account.</param>
    /// <param name="iban">The IBAN.</param>
    /// <returns>A task that fails if the account does not have the IBAN.</returns>
    private async Task RemoveIbanAsync(HttpClient client, string accountName, string iban) =>
        (await DeleteIbanAsync(client, await GetIdAsync(client, accountName), iban)).EnsureSuccessStatusCode();

    /// <summary>Returns what deleting the named account would remove or convert.</summary>
    /// <param name="client">The user's client.</param>
    /// <param name="accountName">The name of the account.</param>
    /// <returns>The numbers of transactions and transfers.</returns>
    private async Task<Deletion> GetDeletionAsync(HttpClient client, string accountName) =>
        (await client.GetFromJsonAsync<Deletion>(
            $"/api/accounts/{await GetIdAsync(client, accountName)}/deletion", _cancellationToken))!;

    /// <summary>Deletes the named account.</summary>
    /// <param name="client">The user's client.</param>
    /// <param name="accountName">The name of the account.</param>
    /// <returns>A task that fails if the account is not deleted.</returns>
    private async Task DeleteAsync(HttpClient client, string accountName) =>
        (await client.DeleteAsync($"/api/accounts/{await GetIdAsync(client, accountName)}", _cancellationToken))
        .EnsureSuccessStatusCode();

    /// <summary>An unknown account is created with the given name.</summary>
    /// <param name="client">The user's client.</param>
    /// <param name="file">The statement.</param>
    /// <param name="accountName">The name for the account if the IBAN is unknown.</param>
    /// <returns>The import summary.</returns>
    private static Task<Summary> ImportAsync(HttpClient client, byte[] file, string accountName = "Neu") =>
        TestApi.ImportAsync<Summary>(client, file, accountName);

    /// <summary>Returns the overview of the accounts, filtered by the query string.</summary>
    /// <param name="client">The user's client.</param>
    /// <param name="query">The query string, which may be empty.</param>
    /// <returns>The overview.</returns>
    private async Task<Overview> GetOverviewAsync(HttpClient client, string query = "") =>
        (await client.GetFromJsonAsync<Overview>("/api/accounts" + query, _cancellationToken))!;

    /// <summary>Also checks that every entry is listed once and that the total agrees.</summary>
    /// <param name="client">The user's client.</param>
    /// <param name="query">The query string, which may be empty.</param>
    /// <returns>The entries of the list.</returns>
    private async Task<Entry[]> ListAsync(HttpClient client, string query = "")
    {
        EntryList list = (await client.GetFromJsonAsync<EntryList>("/api/transactions" + query, _cancellationToken))!;
        Assert.Equal(list.Total, list.Transactions.DistinctBy(entry => entry.Id).Count());
        Assert.Equal(list.Total, list.Transactions.Length);
        return list.Transactions;
    }

    /// <summary>Returns the entries of the named account's side, filtered by the query string.</summary>
    /// <param name="client">The user's client.</param>
    /// <param name="accountName">The name of the account.</param>
    /// <param name="query">Further filters, starting with an ampersand, or empty.</param>
    /// <returns>The entries of the list.</returns>
    private async Task<Entry[]> SidesAsync(HttpClient client, string accountName, string query = "")
    {
        return await ListAsync(client, $"?accountId={await GetIdAsync(client, accountName)}{query}");
    }

    /// <summary>Returns the only entry of the named account.</summary>
    /// <param name="client">The user's client.</param>
    /// <param name="accountName">The name of the account.</param>
    /// <returns>The entry.</returns>
    private async Task<Entry> SideAsync(HttpClient client, string accountName) =>
        (await SidesAsync(client, accountName)).Single();
}
