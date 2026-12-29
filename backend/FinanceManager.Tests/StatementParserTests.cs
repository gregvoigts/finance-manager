using System.Globalization;
using System.Text;
using FinanceManager.Import;
using static FinanceManager.Tests.TestStatement;

namespace FinanceManager.Tests;

/// <summary>
/// Tests how a statement file is read: the header, the rows, the amounts, and the refusals that name their line.
/// </summary>
public class StatementParserTests
{
    /// <summary>
    /// A statement is read the same with or without a byte order mark, with the line number and all original columns of
    /// each row, so that later imports can match the rows.
    /// </summary>
    /// <param name="bom">Whether the file starts with a byte order mark.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Statement_is_read_with_and_without_bom(bool bom)
    {
        byte[] file = Create(
            "22.12.2026",
            "-1.200,55",
            Out("21.12.26", "Bäckerei \"Korn; Mehl\"", "-27", "Brot\nund Brötchen"),
            In("01.12.26", "Beispiel GmbH", "2.500,5", status: "Vorgemerkt"));

        Statement statement = StatementParser.Parse(bom ? [.. Encoding.UTF8.Preamble, .. file] : file);

        Assert.Equal(Iban, statement.Iban);
        Assert.Equal((new DateOnly(2026, 9, 1), new DateOnly(2026, 12, 22)), (statement.From, statement.To));
        Assert.Equal((new DateOnly(2026, 12, 22), -1200.55m), (statement.BalanceDate, statement.Balance));
        Assert.Collection(
            statement.Rows,
            row =>
            {
                Assert.Equal((6, new DateOnly(2026, 12, 21), -27m), (row.Line, row.BookingDate, row.Amount));
                Assert.Equal(("Bäckerei \"Korn; Mehl\"", "Brot\nund Brötchen"), (row.Counterparty, row.Purpose));
                Assert.False(row.Pending);
                Assert.Equal(
                    [
                        "21.12.26", "21.12.26", "Gebucht", "Erika Beispiel", "Bäckerei \"Korn; Mehl\"",
                        "Brot\nund Brötchen", "Ausgang", "DE89370400440532013000", "-27", "", "", ""
                    ],
                    row.Original);
            },
            row =>
            {
                Assert.Equal((8, "Beispiel GmbH", 2500.5m), (row.Line, row.Counterparty, row.Amount));
                Assert.True(row.Pending);
            });
    }

    /// <summary>
    /// German amounts with dots as thousands separators and a comma as decimal separator are read correctly, because
    /// the banks write them that way.
    /// </summary>
    /// <param name="amount">The amount as written in the file.</param>
    /// <param name="expected">The amount that it stands for, in the invariant culture.</param>
    [Theory]
    [InlineData("1.234.567,89", "1234567.89")]
    [InlineData("1234,5", "1234.5")]
    [InlineData("1.234", "1234")]
    [InlineData("0,00", "0")]
    public void German_amounts_are_read(string amount, string expected)
    {
        Statement statement = StatementParser.Parse(Create("22.12.2026", "0", In("21.12.26", "X", amount)));

        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), statement.Rows.Single().Amount);
    }

    /// <summary>
    /// An invalid row refuses the whole statement, and the message names the line and the wrong part, so that the user
    /// can find the error in the file.
    /// </summary>
    /// <param name="type">The transaction type of the row.</param>
    /// <param name="amount">The amount of the row as text.</param>
    /// <param name="reason">A part of the message that the row must produce.</param>
    /// <param name="date">The booking date of the row.</param>
    /// <param name="status">The status of the row.</param>
    [Theory]
    [InlineData("Eingang", "-1,00", "Umsatztyp")]
    [InlineData("Ausgang", "1,00", "Umsatztyp")]
    [InlineData("Umbuchung", "1,00", "Umsatztyp")]
    [InlineData("Eingang", "1.23,00", "Betrag")]
    [InlineData("Eingang", "1,234", "Betrag")]
    [InlineData("Eingang", "1.00", "Betrag")]
    [InlineData("Eingang", "", "Betrag")]
    [InlineData("Eingang", "1234567890123", "Betrag")]
    [InlineData("Eingang", "1,00", "Buchungsdatum", "31.11.26")]
    [InlineData("Eingang", "1,00", "Buchungsdatum", "01.12.2026")]
    [InlineData("Eingang", "1,00", "Status", "01.12.26", "Storniert")]
    public void Invalid_row_is_named_with_its_line(
        string type, string amount, string reason, string date = "01.12.26", string status = "Gebucht")
    {
        byte[] file = Create(
            "22.12.2026", "0", Out("21.12.26", "X", "-1"), Row(date, status, "A", "B", "C", type, amount));

        InvalidStatementException error = Assert.Throws<InvalidStatementException>(() => StatementParser.Parse(file));

        Assert.StartsWith("Zeile 7: ", error.Message);
        Assert.Contains(reason, error.Message);
    }

    /// <summary>
    /// An invalid header or structure line refuses the statement and names its line, so that the user knows where the
    /// file went wrong.
    /// </summary>
    /// <param name="line">The number of the line that is replaced, counting from 1.</param>
    /// <param name="replacement">The text that replaces the line.</param>
    [Theory]
    [InlineData(1, "\"Girokonto\";\"DE02\"")]
    [InlineData(2, "\"Zeitraum:\";\"01.09.26 - 22.12.26\"")]
    [InlineData(2, "\"Zeitraum:\";\"23.12.2026 - 22.12.2026\"")]
    [InlineData(3, "\"Kontostand vom 22.12.26:\";\"1,00 €\"")]
    [InlineData(3, "\"Kontostand vom 22.12.2026:\";\"viel €\"")]
    [InlineData(3, "\"Kontostand vom 22.12.2999:\";\"1,00 €\"")]
    [InlineData(4, "\"x\"")]
    [InlineData(5, "\"Buchungsdatum\";\"Betrag (€)\"")]
    [InlineData(6, "\"21.12.26\";\"21.12.26\"")]
    [InlineData(6, "\"21.12.26\"x")]
    [InlineData(6, "\"21.12.26")]
    public void Invalid_structure_is_named_with_its_line(int line, string replacement)
    {
        string[] lines = Encoding.UTF8.GetString(Create("22.12.2026", "0", Out("21.12.26", "X", "-1"))).Split('\n');
        lines[line - 1] = replacement;

        InvalidStatementException error = Assert.Throws<InvalidStatementException>(
            () => StatementParser.Parse(Encoding.UTF8.GetBytes(string.Join("\r\n", lines))));

        Assert.StartsWith($"Zeile {line}: ", error.Message);
    }

    /// <summary>
    /// A file that is empty, not UTF-8 or contains null characters is refused with a message, because the database
    /// cannot store such text.
    /// </summary>
    [Fact]
    public void Files_that_are_not_statements_are_refused()
    {
        Assert.StartsWith(
            "Zeile 1: ", Assert.Throws<InvalidStatementException>(() => StatementParser.Parse([])).Message);
        // "ä" in Latin-1
        Assert.Contains("UTF-8", Assert.Throws<InvalidStatementException>(() => StatementParser.Parse([0xE4])).Message);
        Assert.Contains("UTF-8", Assert.Throws<InvalidStatementException>(() => StatementParser.Parse([0])).Message);
    }
}
