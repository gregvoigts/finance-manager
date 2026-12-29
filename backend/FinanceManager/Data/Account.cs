using System.Text.RegularExpressions;

namespace FinanceManager.Data;

/// <summary>A bank account that a user has registered.</summary>
public partial class Account
{
    /// <summary>The database key of the account.</summary>
    public int Id { get; set; }
    /// <summary>The user who owns the account.</summary>
    public int UserId { get; set; }
    /// <summary>The name that the user gave the account.</summary>
    public required string Name { get; set; }

    /// <summary>Empty for an account without any. Order them by <see cref="AccountIban.Id"/>.</summary>
    public List<AccountIban> Ibans { get; } = [];

    /// <summary>
    /// The balance date of the newest imported statement. Reported balances do not tell it, because they can also be
    /// entered by hand.
    /// </summary>
    public DateOnly? NewestStatementDate { get; set; }

    /// <summary>The balances reported for the account, at most one per date.</summary>
    public List<ReportedBalance> ReportedBalances { get; } = [];
    /// <summary>The sides of all movements that this account sees.</summary>
    public List<MovementSide> MovementSides { get; } = [];

    /// <summary>Removes all white space from an IBAN and converts it to upper case.</summary>
    /// <param name="iban">The IBAN as typed, or a part of it. It need not be valid.</param>
    /// <returns>The form in which IBANs are stored and compared.</returns>
    public static string NormalizeIban(string iban) =>
        string.Concat(iban.Where(character => !char.IsWhiteSpace(character))).ToUpperInvariant();

    /// <summary>Checks the format of a normalized IBAN, not its checksum.</summary>
    /// <param name="iban">The IBAN as returned by <see cref="NormalizeIban"/>.</param>
    /// <returns>Whether the format is correct.</returns>
    public static bool IsValidIban(string iban) => IbanFormat().IsMatch(iban);

    /// <summary>The country, the check digits and 11 to 30 more characters.</summary>
    /// <returns>The compiled expression.</returns>
    [GeneratedRegex(@"^[A-Z]{2}[0-9]{2}[A-Z0-9]{11,30}\z")]
    private static partial Regex IbanFormat();
}
