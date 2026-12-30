using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace FinanceManager.Tests;

/// <summary>A local server that stands in for LM Studio or Ollama and remembers the requests it received.</summary>
public sealed class FakeAiEndpoint : IAsyncDisposable
{
    /// <summary>A request the server received.</summary>
    /// <param name="Path">The path of the URL.</param>
    /// <param name="Authorization">The header with the key, or null if it was missing.</param>
    /// <param name="Body">The JSON body.</param>
    public record Request(string Path, string? Authorization, JsonElement Body);

    /// <summary>The running server.</summary>
    private readonly WebApplication _server;

    /// <summary>Wraps a server.</summary>
    /// <param name="server">The server, which this object disposes of.</param>
    private FakeAiEndpoint(WebApplication server) => _server = server;

    /// <summary>The URL to enter in the AI settings.</summary>
    public string Url => $"{_server.Urls.Single()}/v1";

    /// <summary>The requests received so far, oldest first.</summary>
    public List<Request> Requests { get; } = [];

    /// <summary>Writes the response to every request. By default the model answers "OK".</summary>
    public Func<HttpContext, Task> Respond { get; set; } = Answer("OK");

    /// <summary>Creates a successful response of the model.</summary>
    /// <param name="content">What the model says, or null for a response without text.</param>
    /// <returns>Writes the response.</returns>
    public static Func<HttpContext, Task> Answer(string? content) => context => context.Response.WriteAsJsonAsync(
        new { choices = new[] { new { message = new { role = "assistant", content } } } });

    /// <summary>Starts a server on a free port.</summary>
    /// <returns>The server, ready for requests.</returns>
    public static async Task<FakeAiEndpoint> StartAsync()
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        WebApplication server = builder.Build();
        var endpoint = new FakeAiEndpoint(server);
        server.Run(async context =>
        {
            JsonElement body = await context.Request.ReadFromJsonAsync<JsonElement>();
            lock (endpoint.Requests)
            {
                endpoint.Requests.Add(new(context.Request.Path, context.Request.Headers.Authorization, body));
            }

            await endpoint.Respond(context);
        });
        await server.StartAsync();
        return endpoint;
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync() => _server.DisposeAsync();
}
