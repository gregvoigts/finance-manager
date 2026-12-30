namespace FinanceManager.Data;

/// <summary>A person who logs in to the app. The first user created is the admin.</summary>
public class User
{
    /// <summary>The database key of the user.</summary>
    public int Id { get; set; }
    /// <summary>The login name, which is unique among the users.</summary>
    public required string Name { get; set; }
    /// <summary>The hashed password, never the plain text.</summary>
    public required string PasswordHash { get; set; }

    /// <summary>Copied into every session; changing it ends all sessions of the user.</summary>
    public Guid SessionStamp { get; set; } = Guid.NewGuid();
}
