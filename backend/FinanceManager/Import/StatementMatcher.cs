namespace FinanceManager.Import;

public static class StatementMatcher
{
    /// <summary>
    /// Returns the rows that are not among the known original rows of the account. Matching is by count: two identical
    /// rows and one known one leave one row.
    /// </summary>
    public static List<StatementRow> ExceptKnown(IEnumerable<StatementRow> rows, IEnumerable<string[]> known)
    {
        var unused = known.CountBy(Key).ToDictionary();
        return [.. rows.Where(row =>
        {
            var key = Key(row.Original);
            var count = unused.GetValueOrDefault(key);
            unused[key] = count - 1;
            return count <= 0;
        })];
    }

    /// <summary>All columns except the status. The parser refuses null characters, so the separator is unambiguous.</summary>
    private static string Key(string[] original) =>
        string.Join('\0', original.Where((_, column) => column != StatementParser.StatusColumn));
}
