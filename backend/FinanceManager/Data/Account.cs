namespace FinanceManager.Data;

public class Account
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

    public List<ReportedBalance> ReportedBalances { get; } = [];

    public static string NormalizeIban(string iban) =>
        string.Concat(iban.Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();
}
