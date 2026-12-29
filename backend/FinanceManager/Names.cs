namespace FinanceManager;

/// <summary>The rule for the names of users, accounts and categories.</summary>
public static class Names
{
    private const int MaxLength = 100;

    /// <summary>Returns a problem if the trimmed name is empty or too long.</summary>
    /// <param name="name">The name to check, already trimmed by the caller.</param>
    /// <returns>A problem result, or null if the name may be used.</returns>
    public static IResult? Check(string name) => name.Length is 0 or > MaxLength
        ? Results.Problem($"Der Name muss 1 bis {MaxLength} Zeichen lang sein.", statusCode: 400)
        : null;
}
