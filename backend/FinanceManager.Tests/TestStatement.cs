using System.Text;

namespace FinanceManager.Tests;

/// <summary>Builds statements in the bank's format from invented data.</summary>
public static class TestStatement
{
    /// <summary>
    /// The IBAN of the account that the test statements belong to, in the form of a valid German IBAN.
    /// </summary>
    public const string Iban = "DE02120300000000202051";

    /// <summary>The header row of a statement, with the bank's column names.</summary>
    public const string Columns =
        "\"Buchungsdatum\";\"Wertstellung\";\"Status\";\"Zahlungspflichtige*r\";\"Zahlungsempfänger*in\";" +
        "\"Verwendungszweck\";\"Umsatztyp\";\"IBAN\";\"Betrag (€)\";\"Gläubiger-ID\";\"Mandatsreferenz\";" +
        "\"Kundenreferenz\"";

    /// <summary>Creates a statement of the test account whose first row is on line 6.</summary>
    /// <param name="balanceDate">The balance date, which is also the end of the period, in German format.</param>
    /// <param name="balance">The reported balance as text, such as <c>1234,56</c>.</param>
    /// <param name="rows">
    /// The rows of the statement, as made by <see cref="Out"/>, <see cref="In"/> or <see cref="Row"/>.
    /// </param>
    /// <returns>The statement as the bank's CSV file, in UTF-8.</returns>
    public static byte[] Create(string balanceDate, string balance, params string[] rows) =>
        CreateFor(Iban, balanceDate, balance, rows);

    /// <summary>Creates a statement of the given account whose period ends on the balance date.</summary>
    /// <param name="iban">The IBAN of the account.</param>
    /// <param name="balanceDate">The balance date, which is also the end of the period, in German format.</param>
    /// <param name="balance">The reported balance as text.</param>
    /// <param name="rows">The rows of the statement.</param>
    /// <returns>The statement as the bank's CSV file, in UTF-8.</returns>
    public static byte[] CreateFor(string iban, string balanceDate, string balance, params string[] rows) =>
        CreateForPeriod($"01.09.2026 - {balanceDate}", iban, balanceDate, balance, rows);

    /// <summary>Creates a statement with the given period and account, which need not be the test account.</summary>
    /// <param name="period">The period as written in the file, such as <c>01.09.2026 - 22.12.2026</c>.</param>
    /// <param name="iban">The IBAN of the account.</param>
    /// <param name="balanceDate">The balance date in German format.</param>
    /// <param name="balance">The reported balance as text.</param>
    /// <param name="rows">The rows of the statement.</param>
    /// <returns>The statement as the bank's CSV file, in UTF-8.</returns>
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

    /// <summary>Returns a row that moves money out of the test account to a payee.</summary>
    /// <param name="date">The booking and value date in German format.</param>
    /// <param name="payee">The payee.</param>
    /// <param name="amount">The amount in euros, negative for money out, as text.</param>
    /// <param name="purpose">The purpose text.</param>
    /// <param name="status">The status, <c>Gebucht</c> or <c>Vorgemerkt</c>.</param>
    /// <returns>The row in the bank's CSV format.</returns>
    public static string Out(
        string date, string payee, string amount, string purpose = "Einkauf", string status = "Gebucht") =>
        Row(date, status, "Erika Beispiel", payee, purpose, "Ausgang", amount);

    /// <summary>Returns a row that moves money into the test account from a payer.</summary>
    /// <param name="date">The booking and value date in German format.</param>
    /// <param name="payer">The payer.</param>
    /// <param name="amount">The amount in euros, positive for money in, as text.</param>
    /// <param name="purpose">The purpose text.</param>
    /// <param name="status">The status, <c>Gebucht</c> or <c>Vorgemerkt</c>.</param>
    /// <returns>The row in the bank's CSV format.</returns>
    public static string In(
        string date, string payer, string amount, string purpose = "Gehalt", string status = "Gebucht") =>
        Row(date, status, payer, "Erika Beispiel", purpose, "Eingang", amount);

    /// <summary>Returns a row of a statement with all its columns.</summary>
    /// <param name="date">The booking and value date in German format.</param>
    /// <param name="status">The status, <c>Gebucht</c> or <c>Vorgemerkt</c>.</param>
    /// <param name="payer">The payer.</param>
    /// <param name="payee">The payee.</param>
    /// <param name="purpose">The purpose text.</param>
    /// <param name="type"><c>Eingang</c> or <c>Ausgang</c>.</param>
    /// <param name="amount">The amount in euros as text.</param>
    /// <param name="iban">The IBAN of the other account, which is any valid one by default.</param>
    /// <param name="reference">The creditor or mandate reference, empty by default.</param>
    /// <returns>The row in the bank's CSV format, with each value quoted.</returns>
    public static string Row(
        string date, string status, string payer, string payee, string purpose, string type, string amount,
        string iban = "DE89370400440532013000", string reference = "") =>
        string.Join(';', new[] { date, date, status, payer, payee, purpose, type, iban, amount, "", "", reference }
            .Select(value => $"\"{value.Replace("\"", "\"\"")}\""));
}
