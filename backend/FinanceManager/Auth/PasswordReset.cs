using FinanceManager.Data;
using Microsoft.EntityFrameworkCore;

namespace FinanceManager.Auth;

/// <summary>The command <c>reset-password</c>, run inside the app container.</summary>
public static class PasswordReset
{
    /// <summary>Asks for the new password and returns the exit code.</summary>
    /// <param name="db">The database of the app.</param>
    /// <returns>0 if the password was changed, otherwise 1.</returns>
    public static async Task<int> RunAsync(AppDbContext db)
    {
        Console.Write($"New password (at least {Passwords.MinLength} characters): ");
        string password = ReadPassword();
        if (password.Length < Passwords.MinLength)
        {
            Console.Error.WriteLine("The password is too short. Nothing was changed.");
            return 1;
        }

        if (await ResetAsync(db, password) is not { } name)
        {
            Console.Error.WriteLine("No user exists yet. Open the app to set one up.");
            return 1;
        }

        Console.WriteLine($"The password of \"{name}\" was changed and all sessions were ended.");
        return 0;
    }

    /// <summary>Resets the password of the admin, who is the first user, and returns their name.</summary>
    /// <param name="db">The database of the app.</param>
    /// <param name="password">The new password in plain text.</param>
    /// <returns>The name of the admin, or null if no user exists yet.</returns>
    public static async Task<string?> ResetAsync(AppDbContext db, string password)
    {
        if (await db.Users.OrderBy(user => user.Id).FirstOrDefaultAsync() is not { } user)
        {
            return null;
        }

        user.PasswordHash = Passwords.Hash(password);
        user.SessionStamp = Guid.NewGuid();
        await db.SaveChangesAsync();
        return user.Name;
    }

    /// <summary>
    /// Reads a password from the console without showing it. With redirected input it reads one line instead.
    /// </summary>
    /// <returns>The typed password, which is empty if nothing was typed.</returns>
    private static string ReadPassword()
    {
        if (Console.IsInputRedirected)
        {
            return Console.ReadLine() ?? "";
        }

        // Console.ReadLine would show the password.
        string password = "";
        while (Console.ReadKey(intercept: true) is { Key: not ConsoleKey.Enter } key)
        {
            if (key.Key != ConsoleKey.Backspace)
            {
                password += char.IsControl(key.KeyChar) ? "" : key.KeyChar;
            }
            else if (password.Length > 0)
            {
                password = password[..^1];
            }
        }

        Console.WriteLine();
        return password;
    }
}
