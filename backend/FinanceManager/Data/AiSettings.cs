namespace FinanceManager.Data;

/// <summary>The LLM endpoint of one user. Without a row, the user has not configured one yet.</summary>
public class AiSettings
{
    /// <summary>The <see cref="ConfidenceThreshold"/> until the user chooses one.</summary>
    public const int DefaultConfidenceThreshold = 70;

    /// <summary>The <see cref="ExamplesPerTransaction"/> until the user chooses a number.</summary>
    public const int DefaultExamplesPerTransaction = 5;

    /// <summary>The <see cref="TransactionsPerRequest"/> until the user chooses a number.</summary>
    public const int DefaultTransactionsPerRequest = 10;

    /// <summary>The <see cref="TimeLimitMinutes"/> until the user chooses a number.</summary>
    public const int DefaultTimeLimitMinutes = 10;

    /// <summary>The longest <see cref="TimeLimitMinutes"/> that a .NET timer can represent, almost 50 days.</summary>
    public const int MaxTimeLimitMinutes = (int)((uint.MaxValue - 1) / 60_000);

    /// <summary>The user these settings belong to. Also the key.</summary>
    public int UserId { get; set; }

    /// <summary>
    /// The base URL of an OpenAI-compatible API, usually ending in <c>/v1</c>, without a trailing slash.
    /// </summary>
    public required string Url { get; set; }

    /// <summary>The name of the model, exactly as the endpoint knows it.</summary>
    public required string Model { get; set; }

    /// <summary>Unencrypted. It must never reach the browser, a log or another URL than <see cref="Url"/>.</summary>
    public string? ApiKey { get; set; }

    /// <summary>In percent. A categorization with a lower confidence is uncertain.</summary>
    public int ConfidenceThreshold { get; set; }

    /// <summary>How many examples at most accompany a transaction. With 0, the AI gets none.</summary>
    public int ExamplesPerTransaction { get; set; }

    /// <summary>How many transactions at most the AI categorizes with one request, at least 1.</summary>
    public int TransactionsPerRequest { get; set; }

    /// <summary>
    /// How long a request may take, including the time to load the model, from 1 to <see cref="MaxTimeLimitMinutes"/>.
    /// </summary>
    public int TimeLimitMinutes { get; set; }
}
