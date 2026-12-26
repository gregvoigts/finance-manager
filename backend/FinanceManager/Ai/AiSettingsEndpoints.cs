using System.Security.Claims;
using FinanceManager.Auth;
using FinanceManager.Data;

namespace FinanceManager.Ai;

public static class AiSettingsEndpoints
{
    /// <param name="ApiKey">Null keeps the stored key, an empty text removes it.</param>
    private record Input(
        string? Url, string? Model, string? ApiKey, int ConfidenceThreshold = AiSettings.DefaultConfidenceThreshold);

    public static void AddAi(this IServiceCollection services)
    {
        services.AddSingleton<CategorizationRunner>();
        services.AddHostedService(provider => provider.GetRequiredService<CategorizationRunner>());
        // Long enough for a local server to load a large model first.
        services.AddHttpClient<ChatCompletionsClient>(client => client.Timeout = TimeSpan.FromMinutes(2))
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                // Transaction data goes only to the address the user entered.
                AllowAutoRedirect = false,
                ConnectTimeout = TimeSpan.FromSeconds(10),
            });
    }

    public static void MapAiSettings(this IEndpointRouteBuilder api)
    {
        api.MapGet("/ai-settings", async (ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken) =>
        {
            var settings = await db.AiSettings.FindAsync([user.GetId()], cancellationToken);
            return new
            {
                Url = settings?.Url ?? "",
                Model = settings?.Model ?? "",
                HasApiKey = settings?.ApiKey is not null,
                ConfidenceThreshold = settings?.ConfidenceThreshold ?? AiSettings.DefaultConfidenceThreshold,
            };
        });

        api.MapPut("/ai-settings", SaveAsync);
        api.MapPost("/ai-settings/test", TestAsync);
    }

    private static async Task<IResult> SaveAsync(
        Input input, ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        // The browser gets the URL back, so it must not contain credentials.
        if (!Uri.TryCreate(input.Url?.Trim(), UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || uri.UserInfo + uri.Query + uri.Fragment != "")
        {
            return Results.Problem(
                "Die Adresse muss mit http:// oder https:// beginnen und darf weder Zugangsdaten noch ? oder # enthalten.",
                statusCode: 400);
        }

        var model = input.Model?.Trim() ?? "";
        if (model == "")
        {
            return Results.Problem("Bitte ein Modell angeben.", statusCode: 400);
        }

        var apiKey = input.ApiKey?.Trim();
        // Other characters do not fit into an HTTP header, and the resulting error would contain the key.
        if (apiKey is not null && apiKey.Any(c => c is < '!' or > '~'))
        {
            return Results.Problem("Der API-Schlüssel enthält ungültige Zeichen.", statusCode: 400);
        }

        if (input.ConfidenceThreshold is < 0 or > 100)
        {
            return Results.Problem("Die Schwelle muss zwischen 0 und 100 % liegen.", statusCode: 400);
        }

        var url = uri.AbsoluteUri.TrimEnd('/');
        var settings = await db.AiSettings.FindAsync([user.GetId()], cancellationToken);
        if (settings is null)
        {
            settings = new AiSettings { UserId = user.GetId(), Url = url, Model = model };
            db.AiSettings.Add(settings);
        }
        else if (apiKey is null && settings.ApiKey is not null && settings.Url != url)
        {
            return Results.Problem(
                "Der gespeicherte API-Schlüssel gilt nur für die bisherige Adresse. Gib ihn für die neue Adresse erneut ein oder entferne ihn.",
                statusCode: 400);
        }

        settings.Url = url;
        settings.Model = model;
        settings.ConfidenceThreshold = input.ConfidenceThreshold;
        if (apiKey is not null)
        {
            settings.ApiKey = apiKey == "" ? null : apiKey;
        }

        await db.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> TestAsync(
        ClaimsPrincipal user, AppDbContext db, ChatCompletionsClient client, CancellationToken cancellationToken)
    {
        if (await db.AiSettings.FindAsync([user.GetId()], cancellationToken) is not { } settings)
        {
            return Results.Problem("Speichere zuerst Adresse und Modell.", statusCode: 400);
        }

        try
        {
            await client.CompleteAsync(settings, "Antworte nur mit OK.", cancellationToken);
            return Results.NoContent();
        }
        catch (AiException e)
        {
            return Results.Problem(e.Message, statusCode: 502);
        }
    }
}
