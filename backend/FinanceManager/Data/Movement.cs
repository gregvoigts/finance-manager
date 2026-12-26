using Microsoft.EntityFrameworkCore;

namespace FinanceManager.Data;

/// <summary>
/// Money moved once, seen from each registered account it touches. One side makes it a transaction, two make it a
/// transfer (ADR 0001). Balances and the list are calculated from the sides.
/// </summary>
public class Movement
{
    public int Id { get; set; }
    public List<MovementSide> Sides { get; } = [];
}

[PrimaryKey(nameof(MovementId), nameof(AccountId))]
[Index(nameof(AccountId), nameof(BookingDate))]
public class MovementSide
{
    public int MovementId { get; set; }
    public Movement Movement { get; set; } = null!;

    public int AccountId { get; set; }
    public Account Account { get; set; } = null!;

    public DateOnly BookingDate { get; set; }
    public DateOnly ValueDate { get; set; }

    /// <summary>Announced by the bank but not final. Booked balances leave such a movement out.</summary>
    public bool Pending { get; set; }

    /// <summary>Negative when money leaves the account.</summary>
    [Precision(18, 2)]
    public decimal Amount { get; set; }

    public required string Counterparty { get; set; }

    /// <summary>Normalized like <see cref="Account.Iban"/>; empty if the statement names none.</summary>
    public required string CounterpartyIban { get; set; }

    public required string Purpose { get; set; }

    /// <summary>All columns of the statement row exactly as in the file, because later imports are matched against them.</summary>
    public required string[] Original { get; set; }
}
