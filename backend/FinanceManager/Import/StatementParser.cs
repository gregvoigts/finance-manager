using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using FinanceManager.Data;

namespace FinanceManager.Import;

public record Statement(
    string Iban, DateOnly From, DateOnly To, DateOnly BalanceDate, decimal Balance, List<StatementRow> Rows);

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
public class InvalidStatementException(string message) : Exception(message)
{
    public InvalidStatementException(int line, string reason) : this($"Zeile {line}: {reason}")
    {
    }
}

public static partial class StatementParser
{
    /// <summary>The position of the "Status" column in <see cref="StatementRow.Original"/>.</summary>
    public const int StatusColumn = 2;

    private static readonly string[] Columns =
    [
        "Buchungsdatum", "Wertstellung", "Status", "Zahlungspflichtige*r", "Zahlungsempfänger*in", "Verwendungszweck",
        "Umsatztyp", "IBAN", "Betrag (€)", "Gläubiger-ID", "Mandatsreferenz", "Kundenreferenz",
    ];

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

        string[] NextHeader(int line) => lines.MoveNext()
            ? lines.Current.Fields
            : throw new InvalidStatementException(line, "Die Datei endet zu früh.");
    }

    private static StatementRow ParseRow(int line, string[] fields)
    {
        if (fields is not [var booked, var valued, var status, var payer, var payee, var purpose, var type, var iban, var amountText, _, _, _])
        {
            throw Invalid($"Erwartet werden {Columns.Length} Spalten, gefunden wurden {fields.Length}.");
        }

        DateOnly bookingDate = ParseDate(booked, "dd.MM.yy") ?? throw Invalid($"Das Buchungsdatum „{booked}“ ist ungültig.");
        DateOnly valueDate = ParseDate(valued, "dd.MM.yy") ?? throw Invalid($"Die Wertstellung „{valued}“ ist ungültig.");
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

        InvalidStatementException Invalid(string reason) => new(line, reason);
    }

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

    /// <summary>Returns each record with the number of its first line, because quoted values may contain line breaks.</summary>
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

    private static DateOnly? ParseDate(string text, string format) =>
        DateOnly.TryParseExact(text, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date) ? date : null;

    private static decimal? ParseAmount(string text) => GermanAmount().IsMatch(text)
        ? decimal.Parse(text.Replace(".", "").Replace(',', '.'), CultureInfo.InvariantCulture)
        : null;

    [GeneratedRegex("""\G(?:"(?<quoted>(?>[^"]+|"")*)"|(?<plain>[^;"\r\n]*))(?<end>;|\r?\n|\z)""")]
    private static partial Regex Field();

    // At most 12 digits before the comma, so that every amount fits the database.
    [GeneratedRegex(@"^-?([0-9]{1,12}|[0-9]{1,3}(\.[0-9]{3}){1,3})(,[0-9]{1,2})?\z")]
    private static partial Regex GermanAmount();
}
