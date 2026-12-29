using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace FinanceManager.Tests;

/// <summary>A local server that stands in for LM Studio or Ollama and remembers the requests it received.</summary>
public sealed class FakeAiEndpoint : IAsyncDisposable
{
    public record Request(string Path, string? Authorization, JsonElement Body);

    private readonly WebApplication _server;

    private FakeAiEndpoint(WebApplication server) => _server = server;

    /// <summary>The URL to enter in the AI settings.</summary>
    public string Url => $"{_server.Urls.Single()}/v1";

    public List<Request> Requests { get; } = [];

    /// <summary>Writes the response to every request. By default the model answers "OK".</summary>
    public Func<HttpContext, Task> Respond { get; set; } = Answer("OK");

    /// <summary>A successful response in which the model says <paramref name="content"/>.</summary>
    public static Func<HttpContext, Task> Answer(string? content) => context => context.Response.WriteAsJsonAsync(
        new { choices = new[] { new { message = new { role = "assistant", content } } } });

    public static async Task<FakeAiEndpoint> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var server = builder.Build();
        var endpoint = new FakeAiEndpoint(server);
        server.Run(async context =>
        {
            var body = await context.Request.ReadFromJsonAsync<JsonElement>();
            lock (endpoint.Requests)
            {
                endpoint.Requests.Add(new(context.Request.Path, context.Request.Headers.Authorization, body));
            }

            await endpoint.Respond(context);
        });
        await server.StartAsync();
        return endpoint;
    }

    public ValueTask DisposeAsync() => _server.DisposeAsync();
}
