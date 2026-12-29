using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using FinanceManager.Data;

namespace FinanceManager.Ai;

/// <summary>The endpoint gave no usable answer.</summary>
/// <param name="message">The reason, in German, so that it can be shown to the user.</param>
/// <param name="innerException">The technical cause, if there is one.</param>
public class AiException(string message, Exception? innerException = null) : Exception(message, innerException);

/// <summary>Talks to any OpenAI-compatible chat completions API, such as LM Studio or Ollama.</summary>
/// <param name="http">Must not have a time limit of its own for a whole request, only one for connecting.</param>
/// <param name="time">Measures the time limit.</param>
public class ChatCompletionsClient(HttpClient http, TimeProvider time)
{
    /// <summary>Explains, in German, a response that does not come from a working AI service.</summary>
    public const string InvalidResponse =
        "Unter dieser Adresse kam keine gültige Antwort eines KI-Dienstes. Die Adresse endet meist auf /v1.";

    /// <summary>Asks the model and waits for its answer up to the time limit of the settings.</summary>
    /// <param name="settings">The endpoint to ask, the model and the time limit.</param>
    /// <param name="prompt">The only message sent to the model.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The text of the model's answer, or null if the response is valid but contains no text.</returns>
    /// <exception cref="AiException">The endpoint cannot be reached, is too slow or answers with an error.</exception>
    public async Task<string?> CompleteAsync(AiSettings settings, string prompt, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{settings.Url}/chat/completions")
        {
            Content = JsonContent.Create(
                new { settings.Model, Messages = new[] { new { Role = "user", Content = prompt } } }),
        };
        if (settings.ApiKey is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey);
        }

        using var timeLimit = new CancellationTokenSource(TimeSpan.FromMinutes(settings.TimeLimitMinutes), time);
        using CancellationTokenSource stop =
            CancellationTokenSource.CreateLinkedTokenSource(timeLimit.Token, cancellationToken);
        try
        {
            using HttpResponseMessage response = await http.SendAsync(request, stop.Token);
            if (!response.IsSuccessStatusCode)
            {
                // Without the response body, because it could repeat the key.
                throw new AiException(Explain(response.StatusCode));
            }

            JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>(stop.Token);
            return body.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString();
        }
        catch (OperationCanceledException exception)
            when (timeLimit.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new AiException(
                "Der KI-Dienst hat nicht rechtzeitig geantwortet. "
                + "Erhöhe das Zeitlimit in den KI-Einstellungen oder nimm ein schnelleres Modell.",
                exception);
        }
        // The other time limit is the one for connecting, for which a longer time limit in the settings would not help.
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AiException(
                "Der KI-Dienst ist nicht erreichbar. "
                + "Entweder ist die Adresse falsch, oder eine Firewall blockiert die Verbindung.",
                exception);
        }
        catch (HttpRequestException exception)
        {
            throw new AiException(
                "Der KI-Dienst ist nicht erreichbar. Prüfe, ob er läuft und ob die Adresse stimmt.", exception);
        }
        // Thrown by the JSON calls above when the body is not JSON or has another structure.
        catch (Exception exception) when (exception
            is JsonException or InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException)
        {
            throw new AiException(InvalidResponse, exception);
        }
    }

    /// <summary>Explains an error status of the endpoint.</summary>
    /// <param name="status">The status of the response.</param>
    /// <returns>What the user can do about it, in German.</returns>
    private static string Explain(HttpStatusCode status) => status switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
            "Der KI-Dienst hat den Zugriff abgelehnt. Prüfe den API-Schlüssel.",
        HttpStatusCode.NotFound =>
            "Der KI-Dienst kennt das Modell oder die Adresse nicht. Die Adresse endet meist auf /v1.",
        _ => $"Der KI-Dienst meldet einen Fehler (Status {(int)status}). Sein Protokoll nennt meist den Grund.",
    };
}
