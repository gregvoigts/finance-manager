using System.Text.RegularExpressions;

namespace FinanceManager.Data;

public partial class Account
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public required string Name { get; set; }

    /// <summary>Always stored normalized, so that the unique index ignores spaces and case.</summary>
    public string? Iban
    {
        get;
        set => field = value is null ? null : NormalizeIban(value);
    }

    /// <summary>
    /// The balance date of the newest imported statement. Reported balances do not tell it, because they can also be
    /// entered by hand.
    /// </summary>
    public DateOnly? NewestStatementDate { get; set; }

    public List<ReportedBalance> ReportedBalances { get; } = [];
    public List<MovementSide> MovementSides { get; } = [];

    public static string NormalizeIban(string iban) =>
        string.Concat(iban.Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();

    /// <summary>Checks the format of a normalized IBAN, not its checksum.</summary>
    public static bool IsValidIban(string iban) => IbanFormat().IsMatch(iban);

    [GeneratedRegex(@"^[A-Z]{2}[0-9]{2}[A-Z0-9]{11,30}\z")]
    private static partial Regex IbanFormat();
}
