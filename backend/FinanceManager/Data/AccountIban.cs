using Microsoft.EntityFrameworkCore;

namespace FinanceManager.Data;

/// <summary>One of an account's IBANs, all of which are of equal standing. A user has each IBAN only once.</summary>
[Index(nameof(UserId), nameof(Iban), IsUnique = true)]
public class AccountIban
{
    /// <summary>Ascends in the order in which IBANs are added.</summary>
    public int Id { get; set; }

    /// <summary>The account that the IBAN belongs to.</summary>
    public int AccountId { get; set; }

    /// <summary>Always the account's user, which the foreign key guarantees. Needed for the unique index.</summary>
    public int UserId { get; set; }

    /// <summary>Always stored normalized, so that the unique index ignores spaces and case.</summary>
    public required string Iban
    {
        get;
        set => field = Account.NormalizeIban(value);
    }
}
