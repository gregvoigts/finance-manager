using System.Security.Claims;
using System.Text.Json;
using FinanceManager.Auth;
using FinanceManager.Data;

namespace FinanceManager.Ai;

/// <summary>Registers the AI services, and lets each user read, save and test the settings for the AI.</summary>
public static class AiSettingsEndpoints
{
    /// <summary>The settings to save.</summary>
    /// <remarks>
    /// The free numbers stay JSON until they are checked, because the framework would refuse an unsuitable one without
    /// an explanation for the user. A missing one stands for the default.
    /// </remarks>
    /// <param name="Url">The base URL of the AI service.</param>
    /// <param name="Model">The name of the model.</param>
    /// <param name="ApiKey">Null keeps the stored key, an empty text removes it.</param>
    /// <param name="ConfidenceThreshold">In percent.</param>
    /// <param name="ExamplesPerTransaction">A whole number from 0.</param>
    /// <param name="TransactionsPerRequest">A whole number from 1.</param>
    /// <param name="TimeLimitMinutes">A whole number from 1.</param>
    private record Input(
        string? Url,
        string? Model,
        string? ApiKey,
        int ConfidenceThreshold = AiSettings.DefaultConfidenceThreshold,
        JsonElement ExamplesPerTransaction = default,
        JsonElement TransactionsPerRequest = default,
        JsonElement TimeLimitMinutes = default);

    /// <summary>Registers the client of the AI service and the background categorization.</summary>
    /// <param name="services">The services of the app.</param>
    public static void AddAi(this IServiceCollection services)
    {
        services.AddSingleton<CategorizationRunner>();
        services.AddHostedService(provider => provider.GetRequiredService<CategorizationRunner>());
        // The client applies the time limit of the user's settings itself.
        services.AddHttpClient<ChatCompletionsClient>(client => client.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                // Transaction data goes only to the address the user entered.
                AllowAutoRedirect = false,
                ConnectTimeout = TimeSpan.FromSeconds(10),
            });
    }

    /// <summary>Adds the endpoints for reading, saving and testing the settings.</summary>
    /// <param name="api">The routes that require a login.</param>
    public static void MapAiSettings(this IEndpointRouteBuilder api)
    {
        api.MapGet("/ai-settings", async (ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken) =>
        {
            AiSettings? settings = await db.AiSettings.FindAsync([user.GetId()], cancellationToken);
            return new
            {
                Url = settings?.Url ?? "",
                Model = settings?.Model ?? "",
                HasApiKey = settings?.ApiKey is not null,
                ConfidenceThreshold = settings?.ConfidenceThreshold ?? AiSettings.DefaultConfidenceThreshold,
                ExamplesPerTransaction = settings?.ExamplesPerTransaction ?? AiSettings.DefaultExamplesPerTransaction,
                TransactionsPerRequest = settings?.TransactionsPerRequest ?? AiSettings.DefaultTransactionsPerRequest,
                TimeLimitMinutes = settings?.TimeLimitMinutes ?? AiSettings.DefaultTimeLimitMinutes,
            };
        });

        api.MapPut("/ai-settings", SaveAsync);
        api.MapPost("/ai-settings/test", TestAsync);
    }

    /// <summary>Checks and saves the settings.</summary>
    /// <param name="input">The settings to save.</param>
    /// <param name="user">The logged-in user, whose settings are saved.</param>
    /// <param name="db">The database.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>Status 204, or 400 with a German explanation if a value is not acceptable.</returns>
    private static async Task<IResult> SaveAsync(
        Input input, ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        // The browser gets the URL back, so it must not contain credentials.
        if (!Uri.TryCreate(input.Url?.Trim(), UriKind.Absolute, out Uri? uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || uri.UserInfo + uri.Query + uri.Fragment != "")
        {
            return Results.Problem(
                "Die Adresse muss mit http:// oder https:// beginnen "
                + "und darf weder Zugangsdaten noch ? oder # enthalten.",
                statusCode: 400);
        }

        string model = input.Model?.Trim() ?? "";
        if (model == "")
        {
            return Results.Problem("Bitte ein Modell angeben.", statusCode: 400);
        }

        string? apiKey = input.ApiKey?.Trim();
        // Other characters do not fit into an HTTP header, and the resulting error would contain the key.
        if (apiKey is not null && apiKey.Any(character => character is < '!' or > '~'))
        {
            return Results.Problem("Der API-Schlüssel enthält ungültige Zeichen.", statusCode: 400);
        }

        if (input.ConfidenceThreshold is < 0 or > 100)
        {
            return Results.Problem("Die Schwelle muss zwischen 0 und 100 % liegen.", statusCode: 400);
        }

        if (!TryReadNumber(
            input.ExamplesPerTransaction,
            AiSettings.DefaultExamplesPerTransaction,
            min: 0,
            max: int.MaxValue,
            out int examplesPerTransaction))
        {
            return Results.Problem(
                $"Die Zahl der Beispiele pro Umsatz muss eine ganze Zahl von 0 bis {int.MaxValue} sein.",
                statusCode: 400);
        }

        if (!TryReadNumber(
            input.TransactionsPerRequest,
            AiSettings.DefaultTransactionsPerRequest,
            min: 1,
            max: int.MaxValue,
            out int transactionsPerRequest))
        {
            return Results.Problem(
                $"Die Zahl der Umsätze pro Anfrage muss eine ganze Zahl von 1 bis {int.MaxValue} sein.",
                statusCode: 400);
        }

        if (!TryReadNumber(
            input.TimeLimitMinutes,
            AiSettings.DefaultTimeLimitMinutes,
            min: 1,
            max: AiSettings.MaxTimeLimitMinutes,
            out int timeLimitMinutes))
        {
            return Results.Problem(
                $"Das Zeitlimit muss eine ganze Zahl von 1 bis {AiSettings.MaxTimeLimitMinutes} Minuten sein.",
                statusCode: 400);
        }

        string url = uri.AbsoluteUri.TrimEnd('/');
        AiSettings? settings = await db.AiSettings.FindAsync([user.GetId()], cancellationToken);
        if (settings is null)
        {
            settings = new AiSettings { UserId = user.GetId(), Url = url, Model = model };
            db.AiSettings.Add(settings);
        }
        else if (apiKey is null && settings.ApiKey is not null && settings.Url != url)
        {
            return Results.Problem(
                "Der gespeicherte API-Schlüssel gilt nur für die bisherige Adresse. "
                + "Gib ihn für die neue Adresse erneut ein oder entferne ihn.",
                statusCode: 400);
        }

        settings.Url = url;
        settings.Model = model;
        settings.ConfidenceThreshold = input.ConfidenceThreshold;
        settings.ExamplesPerTransaction = examplesPerTransaction;
        settings.TransactionsPerRequest = transactionsPerRequest;
        settings.TimeLimitMinutes = timeLimitMinutes;
        if (apiKey is not null)
        {
            settings.ApiKey = apiKey == "" ? null : apiKey;
        }

        await db.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    /// <summary>Reads a whole number that the user could enter freely.</summary>
    /// <param name="input">The value as sent. It is undefined if it was missing.</param>
    /// <param name="defaultValue">The number that a missing value stands for.</param>
    /// <param name="min">The smallest acceptable number.</param>
    /// <param name="max">The largest acceptable number.</param>
    /// <param name="number">The number, only valid if the method returns true.</param>
    /// <returns>False if the value is not a whole number or out of range.</returns>
    private static bool TryReadNumber(JsonElement input, int defaultValue, int min, int max, out int number)
    {
        number = defaultValue;
        return input.ValueKind == JsonValueKind.Undefined
            || (input.ValueKind == JsonValueKind.Number
                && input.TryGetInt32(out number)
                && number >= min
                && number <= max);
    }

    /// <summary>Sends a short prompt to the AI service, using the saved settings.</summary>
    /// <param name="user">The logged-in user, whose settings are tested.</param>
    /// <param name="db">The database.</param>
    /// <param name="client">The client of the AI service.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>
    /// Status 204 if the model answered, 400 without saved settings, or 502 with a German explanation of the failure.
    /// </returns>
    private static async Task<IResult> TestAsync(
        ClaimsPrincipal user, AppDbContext db, ChatCompletionsClient client, CancellationToken cancellationToken)
    {
        if (await db.AiSettings.FindAsync([user.GetId()], cancellationToken) is not { } settings)
        {
            return Results.Problem("Speichere zuerst Adresse und Modell.", statusCode: 400);
        }

        try
        {
            return await client.CompleteAsync(settings, "Antworte nur mit OK.", cancellationToken) is null
                ? Results.Problem(ChatCompletionsClient.InvalidResponse, statusCode: 502)
                : Results.NoContent();
        }
        catch (AiException exception)
        {
            return Results.Problem(exception.Message, statusCode: 502);
        }
    }
}
