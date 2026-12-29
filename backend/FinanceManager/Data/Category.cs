namespace FinanceManager.Data;

/// <summary>
/// A user's label for the purpose of transactions. There are at most two levels: a parent has no parent.
/// </summary>
public class Category
{
    /// <summary>
    /// What a new user starts with. The migrations that added categories and their icons have their own copies for
    /// existing users.
    /// </summary>
    public static readonly (string Name, string Icon)[] Starters =
    [
        ("Wohnen", "home"), ("Lebensmittel", "shopping-cart"), ("Restaurants", "tools-kitchen-2"),
        ("Einkäufe", "shopping-bag"), ("Mobilität", "car"), ("Gesundheit", "heartbeat"),
        ("Versicherungen", "shield-check"), ("Freizeit", "ticket"), ("Reisen", "plane"), ("Gehalt", "cash"),
    ];

    /// <summary>The database key of the category.</summary>
    public int Id { get; set; }
    /// <summary>The user who owns the category.</summary>
    public int UserId { get; set; }
    /// <summary>The name that the user gave the category. Names need not be unique.</summary>
    public required string Name { get; set; }

    /// <summary>
    /// The name of a Tabler icon, such as "shopping-cart". Only the frontend knows which ones the user can choose.
    /// </summary>
    public required string Icon { get; set; }

    /// <summary>The id of the parent category, or null for a top-level category.</summary>
    public int? ParentId { get; set; }
    /// <summary>The parent category, or null for a top-level category.</summary>
    public Category? Parent { get; set; }
}
