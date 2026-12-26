using System.Text;

namespace FinanceManager.Tests;

/// <summary>Builds statements in the bank's format from invented data.</summary>
public static class TestStatement
{
    public const string Iban = "DE02120300000000202051";

    public const string Columns =
        "\"Buchungsdatum\";\"Wertstellung\";\"Status\";\"Zahlungspflichtige*r\";\"Zahlungsempfänger*in\";\"Verwendungszweck\";" +
        "\"Umsatztyp\";\"IBAN\";\"Betrag (€)\";\"Gläubiger-ID\";\"Mandatsreferenz\";\"Kundenreferenz\"";

    /// <summary>The first row is on line 6.</summary>
    public static byte[] Create(string balanceDate, string balance, params string[] rows) =>
        CreateFor(Iban, balanceDate, balance, rows);

    public static byte[] CreateFor(string iban, string balanceDate, string balance, params string[] rows) =>
        CreateForPeriod($"01.09.2026 - {balanceDate}", iban, balanceDate, balance, rows);

    public static byte[] CreateForPeriod(
        string period, string iban, string balanceDate, string balance, params string[] rows) =>
        Encoding.UTF8.GetBytes(string.Join(
            "\n",
            [
                $"\"Girokonto\";\"{iban}\"",
                $"\"Zeitraum:\";\"{period}\"",
                $"\"Kontostand vom {balanceDate}:\";\"{balance} €\"",
                "\"\"",
                Columns,
                .. rows,
                "",
            ]));

    public static string Out(string date, string payee, string amount, string purpose = "Einkauf", string status = "Gebucht") =>
        Row(date, status, "Erika Beispiel", payee, purpose, "Ausgang", amount);

    public static string In(string date, string payer, string amount, string purpose = "Gehalt", string status = "Gebucht") =>
        Row(date, status, payer, "Erika Beispiel", purpose, "Eingang", amount);

    public static string Row(
        string date, string status, string payer, string payee, string purpose, string type, string amount,
        string iban = "DE89370400440532013000", string reference = "") =>
        string.Join(';', new[] { date, date, status, payer, payee, purpose, type, iban, amount, "", "", reference }
            .Select(value => $"\"{value.Replace("\"", "\"\"")}\""));
}
