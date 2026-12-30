using System.Net.Http.Json;
using static FinanceManager.Tests.TestApi;
using static FinanceManager.Tests.TestStatement;

namespace FinanceManager.Tests;

/// <summary>
/// Tests how pending movements are updated, dropped and counted, so that the lists show what the bank has not yet
/// booked.
/// </summary>
/// <param name="app">The app under test.</param>
public class PendingTests(AppFixture app) : IClassFixture<AppFixture>
{
    private const string Pending = "Vorgemerkt";

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    /// <summary>A movement that a newer statement dropped.</summary>
    /// <param name="BookingDate">The booking date.</param>
    /// <param name="Counterparty">The counterparty.</param>
    /// <param name="Purpose">The purpose text.</param>
    /// <param name="Amount">The amount in euros.</param>
    private record Dropped(DateOnly BookingDate, string Counterparty, string Purpose, decimal Amount);

    /// <summary>The answer of an import, with the fields that these tests check.</summary>
    /// <param name="New">The number of new movements.</param>
    /// <param name="AlreadyKnown">The number of rows that were already known.</param>
    /// <param name="NewlyBooked">The number of pending movements that were booked.</param>
    /// <param name="SkippedPending">The number of pending rows that an old statement skipped.</param>
    /// <param name="DroppedPending">The pending movements that were dropped.</param>
    private record Summary(int New, int AlreadyKnown, int NewlyBooked, int SkippedPending, Dropped[] DroppedPending)
    {
        /// <summary>The counts of the answer as a tuple, with the number of dropped movements last.</summary>
        public (int, int, int, int, int) Counts =>
            (New, AlreadyKnown, NewlyBooked, SkippedPending, DroppedPending.Length);
    }

    /// <summary>An account in the overview.</summary>
    /// <param name="Id">The account's number.</param>
    /// <param name="Balance">The booked balance in euros.</param>
    /// <param name="BalanceDate">The date of the balance.</param>
    /// <param name="ProjectedBalance">The balance including the pending movements, in euros.</param>
    private record Account(int Id, decimal Balance, DateOnly BalanceDate, decimal ProjectedBalance);

    /// <summary>The overview of the accounts.</summary>
    /// <param name="Accounts">The accounts.</param>
    /// <param name="Total">The sum of the balances in euros.</param>
    /// <param name="ProjectedTotal">The sum of the projected balances in euros.</param>
    private record Overview(Account[] Accounts, decimal Total, decimal ProjectedTotal);

    /// <summary>A transaction in the list.</summary>
    /// <param name="Id">The number of the transaction.</param>
    /// <param name="BookingDate">The booking date.</param>
    /// <param name="Counterparty">The counterparty.</param>
    /// <param name="Purpose">The purpose text.</param>
    /// <param name="Amount">The amount in euros.</param>
    /// <param name="Pending">Whether the transaction is pending.</param>
    private record Transaction(
        int Id, DateOnly BookingDate, string Counterparty, string Purpose, decimal Amount, bool Pending);

    /// <summary>The answer of the transaction list.</summary>
    /// <param name="Transactions">The transactions.</param>
    /// <param name="Total">The number of all matching transactions.</param>
    private record TransactionList(Transaction[] Transactions, int Total);

    /// <summary>
    /// Pending movements count only toward the projected balance and can be listed alone, so that the booked balance
    /// stays what the bank has booked.
    /// </summary>
    [Fact]
    public async Task Pending_movements_count_only_toward_the_projected_balance_and_can_be_filtered()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await ImportAsync(client, Create(
            "20.12.2026", "100",
            Out("21.12.26", "Kino", "-9", status: Pending),
            Out("18.12.26", "Tankstelle", "-30", status: Pending),
            Out("19.12.26", "Bäckerei", "-2")));
        await ImportAsync(client, CreateFor(
            "DE75512108001245126199", "20.12.2026", "50", In("20.12.26", "Bank", "1", status: Pending)));

        Overview overview = await GetOverviewAsync(client);
        Assert.Equal((150, 112), (overview.Total, overview.ProjectedTotal));
        Assert.Equal(
            [(100, 61), (50, 51)], overview.Accounts.Select(account => (account.Balance, account.ProjectedBalance)));
        Assert.All(overview.Accounts, account => Assert.Equal(new DateOnly(2026, 12, 20), account.BalanceDate));

        // Forward and backward from the reported balance.
        Assert.Equal(150, (await GetOverviewAsync(client, "?date=2026-12-24")).Total);
        Assert.Equal(152, (await GetOverviewAsync(client, "?date=2026-12-17")).Total);

        Assert.Equal(
            [("Kino", true), ("Bank", true), ("Bäckerei", false), ("Tankstelle", true)],
            (await ListAsync(client)).Select(transaction => (transaction.Counterparty, transaction.Pending)));
        Assert.Equal(
            ["Kino", "Bank", "Tankstelle"], (await ListAsync(client, "?pending=true")).Select(t => t.Counterparty));
    }

    /// <summary>
    /// A row that is pending first and booked later becomes booked and is never pending again, so that a repeated
    /// import cannot make a booked movement pending again.
    /// </summary>
    [Fact]
    public async Task Same_row_becomes_booked_but_never_pending_again()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        byte[] pending = Create("20.12.2026", "100", Out("18.12.26", "Kino", "-9", status: Pending));
        byte[] booked = Create("20.12.2026", "91", Out("18.12.26", "Kino", "-9"));

        Assert.Equal((1, 0, 0, 0, 0), (await ImportAsync(client, pending)).Counts);
        int id = (await ListAsync(client)).Single().Id;
        Assert.Equal((0, 1, 0, 0, 0), (await ImportAsync(client, pending)).Counts);
        Assert.Equal((0, 0, 1, 0, 0), (await ImportAsync(client, booked)).Counts);
        Assert.Equal((0, 1, 0, 0, 0), (await ImportAsync(client, pending)).Counts);

        Transaction movement = (await ListAsync(client)).Single();
        Assert.Equal((id, false), (movement.Id, movement.Pending));
    }

    /// <summary>
    /// Identical rows of different status are kept apart, so that a pending movement and its booked twin do not replace
    /// each other.
    /// </summary>
    [Fact]
    public async Task Identical_rows_of_different_status_keep_their_own()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        string booked = Out("18.12.26", "Kino", "-9");
        string pending = Out("18.12.26", "Kino", "-9", status: Pending);

        await ImportAsync(client, Create("20.12.2026", "100", booked, pending));
        Assert.Equal((0, 2, 0, 0, 0), (await ImportAsync(client, Create("20.12.2026", "100", pending, booked))).Counts);
        Assert.Single(await ListAsync(client, "?pending=true"));

        Assert.Equal((0, 1, 1, 0, 0), (await ImportAsync(client, Create("21.12.2026", "91", booked, booked))).Counts);
        Assert.Empty(await ListAsync(client, "?pending=true"));
    }

    /// <summary>
    /// A pending movement follows the bank's changes: a row with a changed date or text updates it, and its booking
    /// replaces the announcement, so that no movement appears twice.
    /// </summary>
    [Fact]
    public async Task Pending_movement_is_updated_by_a_row_with_changed_date_and_text()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await ImportAsync(client, Create("05.12.2026", "100", Out("05.12.26", "KINO", "-9", "Karte", Pending)));
        int id = (await ListAsync(client)).Single().Id;

        // First only the announcement changes, then it is booked exactly 10 days later.
        byte[] changed = Create("08.12.2026", "100", Out("08.12.26", "Kino", "-9", "Karte 1", Pending));
        Assert.Equal((0, 1, 0, 0, 0), (await ImportAsync(client, changed)).Counts);
        Assert.Equal(
            new Transaction(id, new DateOnly(2026, 12, 8), "Kino", "Karte 1", -9, true),
            (await ListAsync(client)).Single());

        byte[] booked = Create("18.12.2026", "91", Out("18.12.26", "Kino GmbH", "-9", "Karte 2"));
        Assert.Equal((0, 0, 1, 0, 0), (await ImportAsync(client, booked)).Counts);
        Assert.Equal(
            new Transaction(id, new DateOnly(2026, 12, 18), "Kino GmbH", "Karte 2", -9, false),
            (await ListAsync(client)).Single());
        Assert.Equal((0, 1, 0, 0, 0), (await ImportAsync(client, booked)).Counts);
    }

    /// <summary>
    /// A pending movement is not updated by a row that differs too much, because an unrelated purchase must not replace
    /// it, so that unrelated purchases stay separate.
    /// </summary>
    [Fact]
    public async Task Pending_movement_is_not_updated_by_a_row_that_differs_too_much()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        // The period ends before the pending movement, so that nothing is dropped.
        await ImportAsync(client, Create("01.12.2026", "100", Out("05.12.26", "Kino", "-9", status: Pending)));

        Assert.Equal((5, 0, 0, 0, 0), (await ImportAsync(client, Create(
            "01.12.2026", "100",
            Out("16.12.26", "Kino", "-9"),
            Out("24.11.26", "Kino", "-9"),
            Out("05.12.26", "Kino", "-9,01"),
            In("05.12.26", "Kino", "9"),
            Row(
                "05.12.26", "Gebucht", "Erika Beispiel", "Kino", "Einkauf", "Ausgang", "-9",
                iban: "DE75512108001245126199"))))
            .Counts);
        Assert.Single(await ListAsync(client, "?pending=true"));
    }

    /// <summary>
    /// When several pending movements could match a row, the one with the same counterparty name wins and then the
    /// nearest date, so that a booking is matched to its own announcement.
    /// </summary>
    [Fact]
    public async Task Competing_candidates_are_resolved_by_name_and_then_by_nearest_date()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await ImportAsync(client, Create(
            "10.12.2026", "100",
            Out("01.12.26", "Kino", "-9", "weit", Pending),
            Out("06.12.26", "Kino", "-9", "nah", Pending),
            Out("09.12.26", "Theater", "-9", "anderer Name", Pending)));
        Dictionary<string, int> ids =
            (await ListAsync(client)).ToDictionary(movement => movement.Purpose, movement => movement.Id);

        // The first row alone would take "nah", but the second one is nearer to it.
        Assert.Equal((0, 0, 3, 0, 0), (await ImportAsync(client, Create(
            "10.12.2026", "73",
            Out("09.12.26", "Kino", "-9", "zu weit"),
            Out("07.12.26", "Kino", "-9", "zu nah"),
            Out("08.12.26", "Bühne", "-9", "zu anderer Name")))).Counts);

        Assert.Equal(
            ids.ToDictionary(movement => "zu " + movement.Key, movement => movement.Value),
            (await ListAsync(client)).ToDictionary(movement => movement.Purpose, movement => movement.Id));
        Assert.Empty(await ListAsync(client, "?pending=true"));
    }

    /// <summary>
    /// A pending movement that a newer statement no longer contains is dropped if the statement's period covers its
    /// date, because the bank has withdrawn it, so that the list keeps no dead announcements.
    /// </summary>
    [Fact]
    public async Task Pending_movement_missing_from_a_newer_statement_is_dropped_if_the_period_covers_it()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await ImportAsync(client, Create(
            "20.12.2026", "100",
            Out("30.11.26", "Vor dem Zeitraum", "-1", status: Pending),
            Out("01.12.26", "Erster Tag", "-2", "Karte", Pending),
            Out("21.12.26", "Letzter Tag", "-3", status: Pending),
            Out("22.12.26", "Nach dem Zeitraum", "-4", status: Pending),
            Out("10.12.26", "Noch da", "-5", status: Pending),
            Out("10.12.26", "Text geändert", "-6", "alt", Pending),
            Out("10.12.26", "Gebucht", "-7")));

        Summary summary = await ImportAsync(client, CreateForPeriod(
            "01.12.2026 - 21.12.2026", Iban, "21.12.2026", "100",
            Out("10.12.26", "Noch da", "-5", status: Pending),
            Out("12.12.26", "Text geändert", "-6", "neu", Pending)));

        Assert.Equal((0, 2, 0, 0, 2), summary.Counts);
        Assert.Equal(
            [
                new Dropped(new DateOnly(2026, 12, 1), "Erster Tag", "Karte", -2),
                new Dropped(new DateOnly(2026, 12, 21), "Letzter Tag", "Einkauf", -3),
            ],
            summary.DroppedPending);
        Assert.Equal(
            ["Nach dem Zeitraum", "Text geändert", "Gebucht", "Noch da", "Vor dem Zeitraum"],
            (await ListAsync(client))
                .OrderByDescending(m => m.BookingDate).ThenBy(m => m.Counterparty).Select(m => m.Counterparty));
    }

    /// <summary>
    /// An old statement that is imported late adds its booked rows, skips its pending rows and drops nothing, because
    /// it cannot show what has changed since its balance date.
    /// </summary>
    [Fact]
    public async Task Late_imported_old_statement_adds_booked_rows_but_skips_pending_ones_and_drops_nothing()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await ImportAsync(client, Create(
            "20.12.2026", "100",
            Out("14.12.26", "Kino", "-9", "neuer Text"),
            Out("10.12.26", "Hotel", "-50", status: Pending),
            Out("11.12.26", "Tankstelle", "-30", "Vormerkung", Pending)));

        byte[] old = Create(
            "15.12.2026", "120",
            Out("12.12.26", "Kino", "-9", "alter Text", Pending),
            Out("12.12.26", "Hotel", "-50", "geändert", Pending),
            Out("11.12.26", "Tankstelle", "-30", "Vormerkung", Pending),
            Out("05.12.26", "Bäckerei", "-2"));
        // The known pending row counts as known. The other two are skipped, also the one that resembles a pending
        // movement.
        Assert.Equal((1, 1, 0, 2, 0), (await ImportAsync(client, old)).Counts);

        Assert.Equal(
            [
                ("Kino", "neuer Text", false), ("Tankstelle", "Vormerkung", true), ("Hotel", "Einkauf", true),
                ("Bäckerei", "Einkauf", false)
            ],
            (await ListAsync(client)).Select(m => (m.Counterparty, m.Purpose, m.Pending)));

        // The old statement does not become the newest one.
        Assert.Equal(2, (await ImportAsync(client, old)).SkippedPending);
    }

    /// <summary>
    /// An old statement books only the movements that were pending at its balance date, so that a purchase announced
    /// after that day is not booked by an older statement.
    /// </summary>
    [Fact]
    public async Task Late_imported_old_statement_books_only_movements_that_were_pending_by_its_balance_date()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await ImportAsync(client, Create(
            "20.12.2026", "100",
            Out("15.12.26", "Hotel", "-50", "angekündigt", Pending),
            Out("16.12.26", "Kino", "-9", "neuer Einkauf", Pending)));

        // The bank cannot have booked a purchase by December 15 that was made after that day.
        byte[] old = Create(
            "15.12.2026", "120", Out("14.12.26", "Hotel", "-50", "gebucht"),
            Out("14.12.26", "Kino", "-9", "alter Einkauf"));
        Assert.Equal((1, 0, 1, 0, 0), (await ImportAsync(client, old)).Counts);
        Assert.Equal((0, 2, 0, 0, 0), (await ImportAsync(client, old)).Counts);

        Assert.Equal(
            [("alter Einkauf", false), ("gebucht", false), ("neuer Einkauf", true)],
            (await ListAsync(client)).Select(m => (m.Purpose, m.Pending)).Order());
    }

    /// <summary>
    /// A balance entered by hand and a second export of the same day do not make a statement old, so that the newest
    /// statement keeps its pending movements.
    /// </summary>
    [Fact]
    public async Task Balance_entered_by_hand_and_second_export_of_the_same_day_do_not_make_a_statement_old()
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await ImportAsync(client, Create("18.12.2026", "100", Out("18.12.26", "Kino", "-9", status: Pending)));
        int id = (await GetOverviewAsync(client)).Accounts.Single().Id;
        (await PostBalanceAsync(client, id, 100, "2026-12-22")).EnsureSuccessStatusCode();

        byte[] newer = Create("20.12.2026", "100", Out("19.12.26", "Hotel", "-50", status: Pending));
        Assert.Equal((1, 0, 0, 0, 1), (await ImportAsync(client, newer)).Counts);
        byte[] sameDay = Create("20.12.2026", "100", Out("20.12.26", "Tankstelle", "-30", status: Pending));
        Assert.Equal((1, 0, 0, 0, 1), (await ImportAsync(client, sameDay)).Counts);
        Assert.Equal("Tankstelle", (await ListAsync(client)).Single().Counterparty);
    }

    /// <summary>Every account is created with the name "Konto" if the statement's one is unknown.</summary>
    /// <param name="client">The client of the user.</param>
    /// <param name="file">The statement.</param>
    /// <returns>The answer of the import.</returns>
    private static Task<Summary> ImportAsync(HttpClient client, byte[] file) =>
        TestApi.ImportAsync<Summary>(client, file, "Konto");

    /// <summary>Returns the overview of the accounts, filtered by the query string.</summary>
    /// <param name="client">The client of the user.</param>
    /// <param name="query">The query string, which may be empty.</param>
    /// <returns>The overview.</returns>
    private async Task<Overview> GetOverviewAsync(HttpClient client, string query = "") =>
        (await client.GetFromJsonAsync<Overview>("/api/accounts" + query, _cancellationToken))!;

    /// <summary>Returns the transactions, filtered by the query string.</summary>
    /// <param name="client">The client of the user.</param>
    /// <param name="query">The query string, which may be empty.</param>
    /// <returns>The transactions of the list.</returns>
    private async Task<Transaction[]> ListAsync(HttpClient client, string query = "") =>
        (await client.GetFromJsonAsync<TransactionList>("/api/transactions" + query, _cancellationToken))!.Transactions;
}
