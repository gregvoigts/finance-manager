using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using FinanceManager.Data;

namespace FinanceManager.Ai;

/// <summary>The endpoint gave no usable answer. The message is German and can be shown to the user.</summary>
public class AiException(string message, Exception? innerException = null) : Exception(message, innerException);

/// <summary>Talks to any OpenAI-compatible chat completions API, such as LM Studio or Ollama.</summary>
public class ChatCompletionsClient(HttpClient http)
{
    /// <summary>Returns the model's answer to the prompt.</summary>
    /// <exception cref="AiException">The endpoint cannot be reached, is too slow or answers with an error.</exception>
    public async Task<string> CompleteAsync(AiSettings settings, string prompt, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{settings.Url}/chat/completions")
        {
            Content = JsonContent.Create(new { settings.Model, Messages = new[] { new { Role = "user", Content = prompt } } }),
        };
        if (settings.ApiKey is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey);
        }

        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                // Without the response body, because it could repeat the key.
                throw new AiException(Explain(response.StatusCode));
            }

            var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
            return body.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString()
                ?? throw new InvalidOperationException("The content is null.");
        }
        catch (OperationCanceledException e) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AiException(
                "Der KI-Dienst hat nicht rechtzeitig geantwortet. Entweder ist die Adresse falsch, eine Firewall blockiert die Verbindung, oder das Modell ist für den Rechner zu langsam.", e);
        }
        catch (HttpRequestException e)
        {
            throw new AiException("Der KI-Dienst ist nicht erreichbar. Prüfe, ob er läuft und ob die Adresse stimmt.", e);
        }
        // Thrown by the JSON calls above when the body is not JSON or has another structure.
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException)
        {
            throw new AiException("Unter dieser Adresse kam keine gültige Antwort eines KI-Dienstes. Die Adresse endet meist auf /v1.", e);
        }
    }

    private static string Explain(HttpStatusCode status) => status switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
            "Der KI-Dienst hat den Zugriff abgelehnt. Prüfe den API-Schlüssel.",
        HttpStatusCode.NotFound =>
            "Der KI-Dienst kennt das Modell oder die Adresse nicht. Die Adresse endet meist auf /v1.",
        _ => $"Der KI-Dienst meldet einen Fehler (Status {(int)status}). Sein Protokoll nennt meist den Grund.",
    };
}
