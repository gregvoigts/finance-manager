using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FinanceManager.Tests;

/// <summary>The settings for the AI and the connection test, against a local fake of the AI service.</summary>
/// <param name="app">The app under test.</param>
public class AiSettingsTests(AppFixture app) : IClassFixture<AppFixture>
{
    private const string Url = "http://ai.example:1234/v1";
    private const string Key = "sk-very-secret";

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    /// <summary>Checks the defaults, and that only their user gets saved settings back, without the key.</summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Settings_are_saved_per_user_and_the_key_is_never_returned()
    {
        await app.CreateLoggedInClientAsync();
        HttpClient client = await NewUserAsync();
        HttpClient other = await NewUserAsync();
        const string Defaults =
            """{"url":"","model":"","hasApiKey":false,"confidenceThreshold":70"""
            + ""","examplesPerTransaction":5,"transactionsPerRequest":10,"timeLimitMinutes":10}""";
        Assert.Equal(Defaults, await GetAsync(client));

        await SaveAsync(client, new
        {
            Url = $" {Url}/ ",
            Model = " qwen ",
            ApiKey = Key,
            ConfidenceThreshold = 85,
            ExamplesPerTransaction = 0,
            TransactionsPerRequest = 1,
            TimeLimitMinutes = 1,
        });

        Assert.Equal(
            $$"""{"url":"{{Url}}","model":"qwen","hasApiKey":true,"confidenceThreshold":85"""
            + ""","examplesPerTransaction":0,"transactionsPerRequest":1,"timeLimitMinutes":1}""",
            await GetAsync(client));
        Assert.Equal(Defaults, await GetAsync(other));
    }

    /// <summary>Checks that numbers no request could use are refused with a message that names the setting.</summary>
    /// <param name="property">The JSON property to send.</param>
    /// <param name="value">The value to send, as JSON.</param>
    /// <param name="explanation">A part of the expected message.</param>
    /// <returns>A task that ends with the test.</returns>
    [Theory]
    [InlineData("examplesPerTransaction", "-1", "Beispiele")]
    [InlineData("examplesPerTransaction", "2.5", "Beispiele")]
    [InlineData("examplesPerTransaction", "2147483648", "Beispiele")]
    [InlineData("examplesPerTransaction", "\"\"", "Beispiele")]
    [InlineData("transactionsPerRequest", "0", "Umsätze pro Anfrage")]
    [InlineData("transactionsPerRequest", "1.5", "Umsätze pro Anfrage")]
    [InlineData("transactionsPerRequest", "2147483648", "Umsätze pro Anfrage")]
    [InlineData("transactionsPerRequest", "\"\"", "Umsätze pro Anfrage")]
    [InlineData("timeLimitMinutes", "0", "Zeitlimit")]
    [InlineData("timeLimitMinutes", "1.5", "Zeitlimit")]
    [InlineData("timeLimitMinutes", "71583", "Zeitlimit")]
    [InlineData("timeLimitMinutes", "1e400", "Zeitlimit")]
    [InlineData("timeLimitMinutes", "null", "Zeitlimit")]
    public async Task Senseless_numbers_are_refused_with_an_explanation(
        string property, string value, string explanation)
    {
        await app.CreateLoggedInClientAsync();
        HttpClient client = await NewUserAsync();
        using var content = new StringContent(
            $$"""{"url":"{{Url}}","model":"m","{{property}}":{{value}}}""", Encoding.UTF8, "application/json");

        HttpResponseMessage response = await client.PutAsync("/api/ai-settings", content, CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(CancellationToken);
        Assert.Contains(explanation, problem!.Detail);
        Assert.Contains("\"url\":\"\"", await GetAsync(client));
    }

    /// <summary>Checks that the largest accepted numbers are not only saved, but also work in a request.</summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task The_largest_accepted_numbers_work()
    {
        await using FakeAiEndpoint endpoint = await FakeAiEndpoint.StartAsync();
        await app.CreateLoggedInClientAsync();
        HttpClient client = await NewUserAsync();

        await SaveAsync(
            client, new { endpoint.Url, Model = "m", ExamplesPerTransaction = int.MaxValue, TimeLimitMinutes = 71582 });

        await TestAsync(client);
    }

    [Theory]
    [InlineData("", "m", null, 70)]
    [InlineData("ai.example/v1", "m", null, 70)]
    [InlineData("/v1", "m", null, 70)]
    [InlineData("ftp://ai.example/v1", "m", null, 70)]
    [InlineData("http://user:password@ai.example/v1", "m", null, 70)]
    [InlineData("http://ai.example/v1?key=secret", "m", null, 70)]
    [InlineData(Url, " ", null, 70)]
    [InlineData(Url, "m", "two\nlines", 70)]
    [InlineData(Url, "m", "schlüssel", 70)]
    [InlineData(Url, "m", null, -1)]
    [InlineData(Url, "m", null, 101)]
    public async Task Invalid_settings_are_refused(string url, string model, string? apiKey, int confidenceThreshold)
    {
        await app.CreateLoggedInClientAsync();
        var client = await NewUserAsync();

        var response = await PutAsync(client, new { url, model, apiKey, confidenceThreshold });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("\"detail\":", await response.Content.ReadAsStringAsync(CancellationToken));
        Assert.Contains("\"url\":\"\"", await GetAsync(client));
    }

    [Fact]
    public async Task A_stored_key_can_be_kept_replaced_and_removed_but_not_carried_over_to_another_url()
    {
        await using var endpoint = await FakeAiEndpoint.StartAsync();
        await using var otherEndpoint = await FakeAiEndpoint.StartAsync();
        await app.CreateLoggedInClientAsync();
        var client = await NewUserAsync();

        await SaveAsync(client, new { endpoint.Url, Model = "a", ApiKey = Key });
        await SaveAsync(client, new { endpoint.Url, Model = "b" });
        await TestAsync(client);
        await SaveAsync(client, new { endpoint.Url, Model = "b", ApiKey = "replaced" });
        await TestAsync(client);

        var moved = await PutAsync(client, new { otherEndpoint.Url, Model = "b" });
        Assert.Equal(HttpStatusCode.BadRequest, moved.StatusCode);
        Assert.Contains("API-Schlüssel", await moved.Content.ReadAsStringAsync(CancellationToken));
        await TestAsync(client);

        await SaveAsync(client, new { otherEndpoint.Url, Model = "b", ApiKey = "" });
        Assert.Contains("\"hasApiKey\":false", await GetAsync(client));
        await TestAsync(client);

        Assert.Equal([$"Bearer {Key}", "Bearer replaced", "Bearer replaced"], endpoint.Requests.Select(r => r.Authorization));
        Assert.Equal([null], otherEndpoint.Requests.Select(r => r.Authorization));
    }

    [Fact]
    public async Task The_connection_test_asks_the_configured_model()
    {
        await using var endpoint = await FakeAiEndpoint.StartAsync();
        await app.CreateLoggedInClientAsync();
        var client = await NewUserAsync();
        var unconfigured = await client.PostAsync("/api/ai-settings/test", null, CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, unconfigured.StatusCode);

        await SaveAsync(client, new { endpoint.Url, Model = "qwen" });
        await TestAsync(client);

        var request = Assert.Single(endpoint.Requests);
        Assert.Equal("/v1/chat/completions", request.Path);
        Assert.Equal("qwen", request.Body.GetProperty("model").GetString());
        Assert.Equal("user", request.Body.GetProperty("messages")[0].GetProperty("role").GetString());
    }

    [Theory]
    [InlineData(401, "", "API-Schlüssel")]
    [InlineData(404, "", "Modell")]
    [InlineData(307, "", "307")]
    [InlineData(500, "", "500")]
    [InlineData(200, "<html>", "keine gültige Antwort")]
    [InlineData(200, "[]", "keine gültige Antwort")]
    [InlineData(200, "{\"choices\":[]}", "keine gültige Antwort")]
    [InlineData(200, "{\"choices\":[{\"message\":{\"content\":null}}]}", "keine gültige Antwort")]
    public async Task The_connection_test_explains_a_failed_answer(int status, string body, string explanation)
    {
        await using var endpoint = await FakeAiEndpoint.StartAsync();
        endpoint.Respond = context =>
        {
            context.Response.StatusCode = status;
            context.Response.Headers.Location = "/elsewhere";
            return context.Response.WriteAsync(body);
        };

        Assert.Contains(explanation, await GetTestErrorAsync(app, endpoint.Url));
        Assert.Single(endpoint.Requests);
    }

    [Fact]
    public async Task The_connection_test_explains_an_unreachable_endpoint()
    {
        var endpoint = await FakeAiEndpoint.StartAsync();
        var url = endpoint.Url;
        await endpoint.DisposeAsync();

        Assert.Contains("nicht erreichbar", await GetTestErrorAsync(app, url));
    }

    /// <summary>Checks that the saved time limit decides how long the connection test waits.</summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task The_connection_test_waits_as_long_as_the_time_limit_allows()
    {
        await using FakeAiEndpoint endpoint = await FakeAiEndpoint.StartAsync();
        endpoint.Respond = async context =>
        {
            await Task.Delay(TimeSpan.FromSeconds(1), context.RequestAborted);
            await FakeAiEndpoint.Answer("OK")(context);
        };
        await using WebApplicationFactory<Program> fastApp = app.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(new FastTimers())));

        Assert.Contains("Zeitlimit", await GetTestErrorAsync(fastApp, endpoint.Url, timeLimitMinutes: 1));

        await app.CreateLoggedInClientAsync();
        HttpClient client = await LogInAsNewUserAsync(fastApp);
        await SaveAsync(client, new { endpoint.Url, Model = "m", TimeLimitMinutes = 1000 });
        await TestAsync(client);
    }

    [Fact]
    public async Task The_key_never_appears_in_logs()
    {
        await using var endpoint = await FakeAiEndpoint.StartAsync();
        using var logs = new LogRecorder();
        await using var loggingApp = app.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddLogging(logging => logging.AddProvider(logs).AddFilter<LogRecorder>(null, LogLevel.Trace))));

        endpoint.Respond = context =>
        {
            context.Response.StatusCode = 401;
            return context.Response.WriteAsync($"Wrong key {Key}");
        };
        Assert.DoesNotContain(Key, await GetTestErrorAsync(loggingApp, endpoint.Url));

        Assert.Equal($"Bearer {Key}", Assert.Single(endpoint.Requests).Authorization);
        Assert.Contains(logs.Entries, entry => entry.Contains(endpoint.Url));
        Assert.DoesNotContain(logs.Entries, entry => entry.Contains(Key));
    }

    /// <summary>Saves the URL with a key for a new user and lets the connection test fail.</summary>
    /// <param name="host">The app to send the requests to. It shares the database of the fixture.</param>
    /// <param name="url">The URL of the AI service.</param>
    /// <param name="timeLimitMinutes">The time limit to save.</param>
    /// <returns>The error of the connection test.</returns>
    private async Task<string> GetTestErrorAsync(
        WebApplicationFactory<Program> host, string url, int timeLimitMinutes = 10)
    {
        await app.CreateLoggedInClientAsync();
        HttpClient client = await LogInAsNewUserAsync(host);
        await SaveAsync(client, new { Url = url, Model = "m", ApiKey = Key, TimeLimitMinutes = timeLimitMinutes });

        HttpResponseMessage response = await client.PostAsync("/api/ai-settings/test", null, CancellationToken);

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(CancellationToken);
        return problem!.Detail!;
    }

    /// <summary>Adds a user and logs in to another instance of the app. The first user must already exist.</summary>
    /// <param name="host">The app to log in to. It shares the database of the fixture.</param>
    /// <returns>A client of that app with the new user's session.</returns>
    private async Task<HttpClient> LogInAsNewUserAsync(WebApplicationFactory<Program> host)
    {
        var name = Guid.NewGuid().ToString();
        await app.AddUserAsync(name);
        HttpClient client = host.CreateClient();
        (await client.PostAsJsonAsync("/api/login", new { Name = name, AppFixture.Password }, CancellationToken))
            .EnsureSuccessStatusCode();
        return client;
    }

    private static async Task TestAsync(HttpClient client) => Assert.Equal(
        HttpStatusCode.NoContent, (await client.PostAsync("/api/ai-settings/test", null, CancellationToken)).StatusCode);

    private async Task<HttpClient> NewUserAsync()
    {
        var name = Guid.NewGuid().ToString();
        await app.AddUserAsync(name);
        return await app.LogInAsync(name);
    }

    private static Task<string> GetAsync(HttpClient client) => client.GetStringAsync("/api/ai-settings", CancellationToken);

    private static async Task SaveAsync(HttpClient client, object settings) =>
        Assert.Equal(HttpStatusCode.NoContent, (await PutAsync(client, settings)).StatusCode);

    private static Task<HttpResponseMessage> PutAsync(HttpClient client, object settings) =>
        client.PutAsJsonAsync("/api/ai-settings", settings, CancellationToken);

    private sealed class LogRecorder : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Entries { get; } = [];

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Enqueue($"{formatter(state, exception)} {exception}");

        public void Dispose()
        {
        }
    }
}
