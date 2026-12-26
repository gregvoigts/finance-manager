namespace FinanceManager.Data;

public class User
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string PasswordHash { get; set; }

    /// <summary>Copied into every session; changing it ends all sessions of the user.</summary>
    public Guid SessionStamp { get; set; } = Guid.NewGuid();
}
