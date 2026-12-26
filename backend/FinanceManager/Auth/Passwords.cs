using FinanceManager.Data;
using Microsoft.AspNetCore.Identity;

namespace FinanceManager.Auth;

public static class Passwords
{
    public const int MinLength = 8;

    private static readonly PasswordHasher<User> Hasher = new();
    private static readonly string UnusedHash = Hash("");

    public static string Hash(string password) => Hasher.HashPassword(null!, password);

    /// <summary>Takes equally long for an unknown user, so the response time does not reveal which names exist.</summary>
    public static bool Verify(User? user, string password) =>
        Hasher.VerifyHashedPassword(null!, user?.PasswordHash ?? UnusedHash, password) != PasswordVerificationResult.Failed
        && user is not null;
}
