using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using FinanceManager.Data;

namespace FinanceManager.Import;

/// <summary>A parsed statement: the rows of one account for one period.</summary>
/// <param name="Iban">The normalized IBAN of the account.</param>
/// <param name="From">The first day of the period.</param>
/// <param name="To">The last day of the period.</param>
/// <param name="BalanceDate">The day of the reported balance.</param>
/// <param name="Balance">The reported balance in euros on that day.</param>
/// <param name="Rows">The rows in the order of the file.</param>
public record Statement(
    string Iban, DateOnly From, DateOnly To, DateOnly BalanceDate, decimal Balance, List<StatementRow> Rows);

/// <summary>One row of a statement, which is one movement as the bank reports it.</summary>
/// <param name="Line">The number of the first line of the row in the file, counting from 1.</param>
/// <param name="BookingDate">The day on which the bank recorded the movement.</param>
/// <param name="ValueDate">The day from which the bank counts the movement for interest.</param>
/// <param name="Pending">Whether the bank has announced the movement without booking it yet.</param>
/// <param name="Counterparty">The other party: the payer for income, the payee for an expense.</param>
/// <param name="CounterpartyIban">The normalized IBAN of the other party, empty if the row names none.</param>
/// <param name="Purpose">The purpose text of the movement.</param>
/// <param name="Amount">Negative for outgoing money.</param>
/// <param name="Original">All columns exactly as in the file.</param>
public record StatementRow(
    int Line,
    DateOnly BookingDate,
    DateOnly ValueDate,
    bool Pending,
    string Counterparty,
    string CounterpartyIban,
    string Purpose,
    decimal Amount,
    string[] Original);

/// <summary>The message is German and shown to the user.</summary>
/// <param name="message">The German message, which is shown to the user.</param>
public class InvalidStatementException(string message) : Exception(message)
{
    /// <summary>Creates the exception for a problem in one line of the file.</summary>
    /// <param name="line">The number of the line, counting from 1.</param>
    /// <param name="reason">What is wrong with the line, in German.</param>
    public InvalidStatementException(int line, string reason) : this($"Zeile {line}: {reason}")
    {
    }
}

/// <summary>
/// Reads a bank's CSV statement. Any invalid part makes the whole file invalid, and the message names its line.
/// </summary>
public static partial class StatementParser
{
    /// <summary>The position of the "Status" column in <see cref="StatementRow.Original"/>.</summary>
    public const int StatusColumn = 2;

    private static readonly string[] Columns =
    [
        "Buchungsdatum", "Wertstellung", "Status", "Zahlungspflichtige*r", "Zahlungsempfänger*in", "Verwendungszweck",
        "Umsatztyp", "IBAN", "Betrag (€)", "Gläubiger-ID", "Mandatsreferenz", "Kundenreferenz",
    ];

    /// <summary>Reads the account, period, reported balance and rows of a statement file.</summary>
    /// <param name="file">The bytes of the file, which must be UTF-8 text.</param>
    /// <returns>The statement, with its rows in the order of the file.</returns>
    /// <exception cref="InvalidStatementException">Any part of the file is invalid.</exception>
    public static Statement Parse(byte[] file)
    {
        using IEnumerator<(int Line, string[] Fields)> lines = ReadCsv(Decode(file)).GetEnumerator();

        if (NextHeader(1) is not [_, var iban] || !Account.IsValidIban(iban = Account.NormalizeIban(iban)))
        {
            throw new InvalidStatementException(1, "Hier müssen die Kontoart und die IBAN des Kontos stehen.");
        }

        if (NextHeader(2) is not ["Zeitraum:", var period]
            || period.Split(" - ") is not [var first, var last]
            || ParseDate(first, "dd.MM.yyyy") is not { } from
            || ParseDate(last, "dd.MM.yyyy") is not { } to
            || from > to)
        {
            throw new InvalidStatementException(2, "Hier muss der Zeitraum stehen, etwa „01.09.2026 - 22.12.2026“.");
        }

        if (NextHeader(3) is not [var balanceLabel, var balanceText]
            || ParseDate(balanceLabel, "'Kontostand vom 'dd.MM.yyyy':'") is not { } balanceDate
            || ParseAmount(balanceText.TrimEnd('€').TrimEnd()) is not { } balance)
        {
            throw new InvalidStatementException(3, "Hier muss der Kontostand mit seinem Datum stehen.");
        }

        if (ReportedBalance.IsInFuture(balanceDate))
        {
            throw new InvalidStatementException(3, "Das Datum des Kontostands liegt in der Zukunft.");
        }

        if (NextHeader(4) is not [""])
        {
            throw new InvalidStatementException(4, "Diese Zeile muss leer sein.");
        }

        if (!NextHeader(5).SequenceEqual(Columns))
        {
            throw new InvalidStatementException(5, "Die Spalten entsprechen nicht dem erwarteten Format.");
        }

        var rows = new List<StatementRow>();
        while (lines.MoveNext())
        {
            if (lines.Current.Fields is not [""])
            {
                rows.Add(ParseRow(lines.Current.Line, lines.Current.Fields));
            }
        }

        return new Statement(iban, from, to, balanceDate, balance, rows);

        // Returns the fields of the next line, or throws an exception that names the given line if the file ends.
        string[] NextHeader(int line) => lines.MoveNext()
            ? lines.Current.Fields
            : throw new InvalidStatementException(line, "Die Datei endet zu früh.");
    }

    /// <summary>Parses one row of the statement, after its fields were read.</summary>
    /// <param name="line">The number of the first line of the row.</param>
    /// <param name="fields">The fields of the row, in the order of the columns.</param>
    /// <returns>The row, with the amount, the dates and the status read from the fields.</returns>
    /// <exception cref="InvalidStatementException">A field is missing or has a wrong format.</exception>
    private static StatementRow ParseRow(int line, string[] fields)
    {
        if (fields is not [var booked, var valued, var status, var payer, var payee, var purpose, var type, var iban,
                var amountText, _, _, _])
        {
            throw Invalid($"Erwartet werden {Columns.Length} Spalten, gefunden wurden {fields.Length}.");
        }

        DateOnly bookingDate =
            ParseDate(booked, "dd.MM.yy") ?? throw Invalid($"Das Buchungsdatum „{booked}“ ist ungültig.");
        DateOnly valueDate =
            ParseDate(valued, "dd.MM.yy") ?? throw Invalid($"Die Wertstellung „{valued}“ ist ungültig.");
        bool pending = status switch
        {
            "Gebucht" => false,
            "Vorgemerkt" => true,
            _ => throw Invalid($"Der Status „{status}“ ist unbekannt."),
        };
        decimal amount = ParseAmount(amountText) ?? throw Invalid($"Der Betrag „{amountText}“ ist ungültig.");
        string counterparty = type switch
        {
            "Eingang" when amount >= 0 => payer,
            "Ausgang" when amount <= 0 => payee,
            "Eingang" or "Ausgang" => throw Invalid($"Der Umsatztyp „{type}“ passt nicht zum Betrag „{amountText}“."),
            _ => throw Invalid($"Der Umsatztyp „{type}“ ist unbekannt."),
        };
        return new StatementRow(
            line, bookingDate, valueDate, pending, counterparty, Account.NormalizeIban(iban), purpose, amount, fields);

        // Creates the exception for a problem in the row that is being read.
        InvalidStatementException Invalid(string reason) => new(line, reason);
    }

    /// <summary>
    /// Decodes the file as UTF-8 and removes a leading byte order mark. Null characters are refused, because Postgres
    /// cannot store them.
    /// </summary>
    /// <param name="file">The bytes of the file.</param>
    /// <returns>The text of the file.</returns>
    /// <exception cref="InvalidStatementException">The file is not UTF-8 text or contains null characters.</exception>
    private static string Decode(byte[] file)
    {
        try
        {
            string text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(file);
            // Postgres cannot store null characters.
            if (!text.Contains('\0'))
            {
                return text.TrimStart('\uFEFF');
            }
        }
        catch (DecoderFallbackException)
        {
        }

        throw new InvalidStatementException("Die Datei ist keine Textdatei in UTF-8.");
    }

    /// <summary>
    /// Returns each record with the number of its first line, because quoted values may contain line breaks.
    /// </summary>
    /// <param name="text">The text of the file, without a byte order mark.</param>
    /// <returns>Each record with the number of its first line and its fields.</returns>
    /// <exception cref="InvalidStatementException">A quoted field is not closed properly.</exception>
    private static IEnumerable<(int Line, string[] Fields)> ReadCsv(string text)
    {
        int line = 1;
        int firstLine = 1;
        int position = 0;
        var fields = new List<string>();
        while (position < text.Length || fields.Count > 0)
        {
            Match match = Field().Match(text, position);
            if (!match.Success)
            {
                throw new InvalidStatementException(firstLine, "Die Anführungszeichen sind fehlerhaft.");
            }

            fields.Add(match.Groups["quoted"].Success
                ? match.Groups["quoted"].Value.Replace("\"\"", "\"")
                : match.Groups["plain"].Value);
            position += match.Length;
            line += match.ValueSpan.Count('\n');
            if (match.Groups["end"].Value != ";")
            {
                yield return (firstLine, [.. fields]);
                fields.Clear();
                firstLine = line;
            }
        }
    }

    /// <summary>Parses a date in the given format, which must match the text exactly.</summary>
    /// <param name="text">The text to parse.</param>
    /// <param name="format">The format, such as <c>dd.MM.yyyy</c>.</param>
    /// <returns>The date, or null if the text does not match the format.</returns>
    private static DateOnly? ParseDate(string text, string format) =>
        DateOnly.TryParseExact(text, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date)
            ? date
            : null;

    /// <summary>Parses an amount in German notation, such as „-1.234,50“.</summary>
    /// <param name="text">The amount as written in the file.</param>
    /// <returns>The amount in euros, or null if the text is not an amount in that notation.</returns>
    private static decimal? ParseAmount(string text) => GermanAmount().IsMatch(text)
        ? decimal.Parse(text.Replace(".", "").Replace(',', '.'), CultureInfo.InvariantCulture)
        : null;

    /// <summary>
    /// The pattern of one CSV field: a quoted field, or a plain one up to a semicolon or a line break.
    /// </summary>
    /// <returns>The compiled expression.</returns>
    [GeneratedRegex("""\G(?:"(?<quoted>(?>[^"]+|"")*)"|(?<plain>[^;"\r\n]*))(?<end>;|\r?\n|\z)""")]
    private static partial Regex Field();

    /// <summary>
    /// The pattern of an amount in German notation: an optional minus sign, digits with optional dots as thousands
    /// separators, and up to two decimals after a comma.
    /// </summary>
    /// <returns>The compiled expression.</returns>
    // At most 12 digits before the comma, so that every amount fits the database.
    [GeneratedRegex(@"^-?([0-9]{1,12}|[0-9]{1,3}(\.[0-9]{3}){1,3})(,[0-9]{1,2})?\z")]
    private static partial Regex GermanAmount();
}
