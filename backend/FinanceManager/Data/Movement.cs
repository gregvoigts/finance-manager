using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;

namespace FinanceManager.Data;

/// <summary>
/// Money moved once, seen from each registered account it touches. One side makes it a transaction, two make it a
/// transfer (ADR 0001). Balances and the list are calculated from the sides.
/// </summary>
public class Movement
{
    /// <summary>The database key of the movement.</summary>
    public int Id { get; set; }
    /// <summary>The sides of the movement, one for each registered account that it touches.</summary>
    public List<MovementSide> Sides { get; } = [];

    /// <summary>Always null for a transfer. Set it together with <see cref="CategorizedBy"/>.</summary>
    public int? CategoryId { get; set; }
    /// <summary>The category of the movement, or null if it has none.</summary>
    public Category? Category { get; set; }

    /// <summary>Null if and only if there is no category.</summary>
    public Categorizer? CategorizedBy { get; set; }

    /// <summary>
    /// The AI's own estimate in percent of how likely its categorization is correct. Null if it made none.
    /// </summary>
    public int? Confidence { get; set; }

    /// <summary>
    /// Clears the category and everything known about its assignment. Call it whenever a transaction becomes a
    /// transfer.
    /// </summary>
    public void RemoveCategory()
    {
        CategoryId = null;
        CategorizedBy = null;
        Confidence = null;
    }
}

/// <summary>Who assigned a category. The AI never replaces a user's categorization.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Categorizer>))]
public enum Categorizer
{
    /// <summary>A user assigned the category by hand.</summary>
    User,
    /// <summary>The AI assigned the category.</summary>
    Ai,
}

/// <summary>A movement as one account sees it.</summary>
[PrimaryKey(nameof(MovementId), nameof(AccountId))]
[Index(nameof(AccountId), nameof(BookingDate))]
public class MovementSide
{
    /// <summary>The id of the movement that this side belongs to.</summary>
    public int MovementId { get; set; }
    /// <summary>The movement that this side belongs to.</summary>
    public Movement Movement { get; set; } = null!;

    /// <summary>The id of the account that sees the movement.</summary>
    public int AccountId { get; set; }
    /// <summary>The account that sees the movement.</summary>
    public Account Account { get; set; } = null!;

    /// <summary>The day on which the bank recorded the movement on this account.</summary>
    public DateOnly BookingDate { get; set; }
    /// <summary>The day from which the bank counts the movement for interest.</summary>
    public DateOnly ValueDate { get; set; }

    /// <summary>Announced by the bank but not final. Booked balances leave such a movement out.</summary>
    public bool Pending { get; set; }

    /// <summary>Negative when money leaves the account.</summary>
    [Precision(18, 2)]
    public decimal Amount { get; set; }

    /// <summary>The other party: the external counterparty, or the other account's name in a transfer.</summary>
    public required string Counterparty { get; set; }

    /// <summary>
    /// Normalized like <see cref="AccountIban.Iban"/>; empty if the statement names none. Null for an unknown side
    /// whose other account had no IBAN, because no row, not even one without an IBAN, may be taken for that side by its
    /// IBAN.
    /// </summary>
    public required string? CounterpartyIban { get; set; }

    /// <summary>The purpose text of the movement, as the statement gives it.</summary>
    public required string Purpose { get; set; }

    /// <summary>
    /// All columns of the statement row exactly as in the file, because later imports are matched against them. Null
    /// for the unknown side of a half-known transfer: no statement of this account has shown the movement yet. It stays
    /// null when the other account is deleted, so a transaction can also have none.
    /// </summary>
    public string[]? Original { get; set; }

    /// <summary>Creates the unknown side of a transfer whose other side is known.</summary>
    /// <param name="account">The account whose statement has not shown the transfer yet.</param>
    /// <param name="known">The other side. Its account and that account's IBANs must be loaded.</param>
    /// <returns>The new side, not yet part of the movement.</returns>
    public static MovementSide CreateUnknown(Account account, MovementSide known)
    {
        var side = new MovementSide
        {
            Account = account,
            Counterparty = "",
            // This account's statement will name the same IBAN, so that its row finds this side.
            CounterpartyIban = known.Account.Ibans.MinBy(iban => iban.Id)?.Iban,
            Purpose = "",
        };
        side.Mirror(known);
        return side;
    }

    /// <summary>
    /// Makes this the unknown side, which uses the dates and status of the known one. Keeps the counterparty IBAN: the
    /// statements may name another one than the known account's if the user merged the transfer, and a row that
    /// reappears must find this side.
    /// </summary>
    /// <param name="known">The other side of the same movement. Its account must be loaded.</param>
    public void Mirror(MovementSide known)
    {
        BookingDate = known.BookingDate;
        ValueDate = known.ValueDate;
        Pending = known.Pending;
        Amount = -known.Amount;
        Counterparty = known.Account.Name;
        Purpose = known.Purpose;
        Original = null;
    }
}
