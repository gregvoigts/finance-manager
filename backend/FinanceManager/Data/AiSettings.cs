namespace FinanceManager.Data;

/// <summary>The LLM endpoint of one user. Without a row, the user has not configured one yet.</summary>
public class AiSettings
{
    public const int DefaultConfidenceThreshold = 70;

    public int UserId { get; set; }

    /// <summary>The base URL of an OpenAI-compatible API, usually ending in <c>/v1</c>, without a trailing slash.</summary>
    public required string Url { get; set; }

    public required string Model { get; set; }

    /// <summary>Unencrypted. It must never reach the browser, a log or another URL than <see cref="Url"/>.</summary>
    public string? ApiKey { get; set; }

    /// <summary>In percent. A categorization with a lower confidence is uncertain.</summary>
    public int ConfidenceThreshold { get; set; }
}
