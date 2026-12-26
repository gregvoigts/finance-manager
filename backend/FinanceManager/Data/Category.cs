namespace FinanceManager.Data;

/// <summary>A user's label for the purpose of transactions. There are at most two levels: a parent has no parent.</summary>
public class Category
{
    /// <summary>What a new user starts with. The migration that added categories has its own copy for existing users.</summary>
    public static readonly string[] StarterNames =
    [
        "Wohnen", "Lebensmittel", "Restaurants", "Einkäufe", "Mobilität", "Gesundheit", "Versicherungen", "Freizeit",
        "Reisen", "Gehalt",
    ];

    public int Id { get; set; }
    public int UserId { get; set; }
    public required string Name { get; set; }

    public int? ParentId { get; set; }
    public Category? Parent { get; set; }
}
