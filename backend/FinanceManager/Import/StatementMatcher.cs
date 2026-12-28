using FinanceManager.Data;

namespace FinanceManager.Import;

/// <summary>
/// Pairs a statement's rows with movements of its account. Each step considers only the rows and movements that the
/// steps before it left over, so each of them is used once.
/// </summary>
/// <param name="rows">The rows in the order of the file.</param>
/// <param name="sides">The account's sides of the movements that the rows can match, with all sides loaded.</param>
public class StatementMatcher(IEnumerable<StatementRow> rows, IEnumerable<MovementSide> sides)
{
    /// <summary>How many days the booking dates of a transfer's two sides may be apart to recognize it.</summary>
    public const int MaxTransferDays = 5;

    private const int MaxPendingDays = 10;

    /// <summary>The rows not matched so far, in the order of the file.</summary>
    public List<StatementRow> Rows { get; } = [.. rows];

    /// <summary>The movements not matched so far.</summary>
    public List<MovementSide> Sides { get; } = [.. sides];

    public List<(StatementRow Row, MovementSide Side)> Matches { get; } = [];

    /// <summary>
    /// Step 1: all columns except the status are equal. Matching is by count: two identical rows and one known movement
    /// leave one row.
    /// </summary>
    public void MatchKnown()
    {
        // Rows with the same status go first, so that a booked row does not take the pending one of two identical movements.
        MatchEqual(row => (row.Pending, Key(row.Original)), side => (side.Pending, Key(side.Original!)));
        MatchEqual(row => Key(row.Original), side => Key(side.Original!));
    }

    /// <summary>
    /// Step 2: the row is a later version of a pending movement, booked or still pending. The same counterparty name
    /// wins, then the nearest date.
    /// </summary>
    /// <param name="lastDay">Movements booked after this day are ignored.</param>
    public void MatchPending(DateOnly lastDay) => MatchSimilar(
        Sides.Where(side => side.Pending && side.Original is not null && side.BookingDate <= lastDay),
        (row, side) => row.CounterpartyIban == side.CounterpartyIban,
        MaxPendingDays,
        preferSameName: true);

    /// <summary>
    /// Step 3: the row is this account's side of a half-known transfer, which so far only the other account's statement
    /// has shown, or a transaction left over from one whose other account was deleted. The nearest date wins.
    /// </summary>
    /// <remarks>
    /// The row may name any IBAN of the other account. If the IBAN belongs to no account, the one remembered on the
    /// unknown side counts: the user may have merged the transfer, or deleted the other account.
    /// </remarks>
    /// <param name="accounts">All accounts of the user, including the statement's own, by each of their IBANs.</param>
    public void MatchTransfers(IReadOnlyDictionary<string, Account> accounts) => MatchSimilar(
        Sides.Where(side => side.Original is null),
        (row, side) => accounts.TryGetValue(row.CounterpartyIban, out Account? owner)
            ? side.AccountId != owner.Id && side.Movement.Sides.Exists(either => either.AccountId == owner.Id)
            : row.CounterpartyIban == side.CounterpartyIban,
        MaxTransferDays,
        preferSameName: false);

    /// <summary>Matches rows with movements of the same amount and a similar date, the nearest first.</summary>
    /// <param name="candidates">The movements to consider.</param>
    /// <param name="hasSameCounterparty">Whether the IBANs allow that a row and a movement are the same.</param>
    /// <param name="maxDays">How many days the booking dates may be apart.</param>
    /// <param name="preferSameName">Whether an equal counterparty name takes precedence over the date.</param>
    private void MatchSimilar(
        IEnumerable<MovementSide> candidates, Func<StatementRow, MovementSide, bool> hasSameCounterparty, int maxDays,
        bool preferSameName) => Match(Rows
        .Join(candidates, row => row.Amount, side => side.Amount, (row, side) => (Row: row, Side: side))
        .Where(pair => DaysApart(pair) <= maxDays && hasSameCounterparty(pair.Row, pair.Side))
        .OrderByDescending(pair => preferSameName && pair.Row.Counterparty == pair.Side.Counterparty)
        .ThenBy(DaysApart));

    private void MatchEqual<TKey>(Func<StatementRow, TKey> rowKey, Func<MovementSide, TKey> sideKey) where TKey : notnull
    {
        var unused = Sides
            .Where(side => side.Original is not null)
            .GroupBy(sideKey)
            .ToDictionary(group => group.Key, group => new Queue<MovementSide>(group));
        Match([.. Rows
            .Where(row => unused.TryGetValue(rowKey(row), out var equal) && equal.Count > 0)
            .Select(row => (row, unused[rowKey(row)].Dequeue()))]);
    }

    /// <summary>Accepts the pairs in the given order, skipping those whose row or movement is already used.</summary>
    private void Match(IEnumerable<(StatementRow Row, MovementSide Side)> pairs)
    {
        var usedRows = new HashSet<StatementRow>();
        var usedSides = new HashSet<MovementSide>();
        foreach (var pair in pairs)
        {
            if (!usedRows.Contains(pair.Row) && usedSides.Add(pair.Side))
            {
                usedRows.Add(pair.Row);
                Matches.Add(pair);
            }
        }

        Rows.RemoveAll(usedRows.Contains);
        Sides.RemoveAll(usedSides.Contains);
    }

    private static int DaysApart((StatementRow Row, MovementSide Side) pair) =>
        Math.Abs(pair.Row.BookingDate.DayNumber - pair.Side.BookingDate.DayNumber);

    /// <summary>All columns except the status. The parser refuses null characters, so the separator is unambiguous.</summary>
    private static string Key(string[] original) =>
        string.Join('\0', original.Where((_, column) => column != StatementParser.StatusColumn));
}
