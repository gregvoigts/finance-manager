using FinanceManager.Data;
using Microsoft.AspNetCore.Identity;

namespace FinanceManager.Auth;

/// <summary>Hashes passwords and checks them against the stored hashes.</summary>
public static class Passwords
{
    /// <summary>The fewest characters that a password may have.</summary>
    public const int MinLength = 8;

    private static readonly PasswordHasher<User> Hasher = new();
    private static readonly string UnusedHash = Hash("");

    /// <summary>Hashes a password, with a salt, for storing it in the user's record.</summary>
    /// <param name="password">The password in plain text.</param>
    /// <returns>The hash to store, which contains the salt and the parameters of the algorithm.</returns>
    public static string Hash(string password) => Hasher.HashPassword(null!, password);

    /// <summary>
    /// Checks a password against a user's stored hash. The check takes equally long for an unknown user, so that the
    /// response time does not reveal which names exist.
    /// </summary>
    /// <param name="user">The user with the entered name, or null if there is none.</param>
    /// <param name="password">The password in plain text.</param>
    /// <returns>Whether the password is correct for the user; always false for an unknown user.</returns>
    public static bool Verify(User? user, string password) =>
        Hasher.VerifyHashedPassword(null!, user?.PasswordHash ?? UnusedHash, password)
            != PasswordVerificationResult.Failed
        && user is not null;
}
