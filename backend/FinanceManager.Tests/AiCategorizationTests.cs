using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using static FinanceManager.Tests.TestStatement;

namespace FinanceManager.Tests;

/// <summary>Categories assigned in the background by the AI, which a local fake replaces.</summary>
public class AiCategorizationTests(AppFixture app) : IClassFixture<AppFixture>
{
    private const string Savings = "DE75512108001245126199";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    private record Category(int Id, string Name);

    private record Entry(
        int Id, string? TransferAccountName, string Purpose, int? CategoryId, string? CategorizedBy, int? Confidence, bool Uncertain);

    private record EntryList(Entry[] Transactions, int Total);

    private record Status(bool Active, string? Error);

    [Fact]
    public async Task Import_lets_the_ai_categorize_and_the_list_marks_and_filters_its_choices()
    {
        await using var endpoint = await FakeAiEndpoint.StartAsync();
        var client = await CreateGiroAsync(endpoint);
        var fun = await CreateCategoryAsync(client, "Freizeit");
        endpoint.Respond = context => Answer(fun, endpoint.Requests.Count == 1 ? 69 : 70)(context);

        await ImportAsync(client, Out("10.12.26", "Zoo", "-9", "Tiere"), Out("10.12.26", "Kino", "-9", "Film"));
        await WaitForEndAsync(client);
        endpoint.Respond = FakeAiEndpoint.Answer("OK");
        await ImportAsync(client, Out("10.12.26", "Bar", "-9", "Bier"), Out("10.12.26", "Amt", "-9", "Pass"));
        await WaitForEndAsync(client);
        await CategorizeAsync(client, "Bier", fun);

        var entries = (await ListAsync(client)).ToDictionary(entry => entry.Purpose);
        Assert.Equal((fun, "Ai", 69, true), Describe(entries["Tiere"]));
        Assert.Equal((fun, "Ai", 70, false), Describe(entries["Film"]));
        Assert.Equal((fun, "User", null, false), Describe(entries["Bier"]));
        Assert.Equal((null, null, null, false), Describe(entries["Pass"]));
        Assert.Equal(["Film", "Tiere"], await PurposesAsync(client, "?ai=true"));
        Assert.Equal(["Tiere"], await PurposesAsync(client, "?uncertain=true"));

        // The current threshold decides, also for earlier answers.
        await ConfigureAsync(client, endpoint, threshold: 71);
        Assert.Equal(["Film", "Tiere"], await PurposesAsync(client, "?uncertain=true"));

        await CategorizeAsync(client, "Film", fun);
        Assert.Equal((fun, "User", null, false), Describe((await ListAsync(client)).Single(entry => entry.Purpose == "Film")));
        Assert.Equal(["Tiere"], await PurposesAsync(client, "?ai=true"));
    }

    [Fact]
    public async Task Request_contains_the_transaction_the_categories_and_the_users_own_examples_only()
    {
        await using var endpoint = await FakeAiEndpoint.StartAsync();
        var stranger = await CreateGiroAsync(null);
        var foreign = await CreateCategoryAsync(stranger, "Fremd");
        await ImportAsync(stranger, Out("10.12.26", "Rewe Nord", "-1", "fremd"));
        await CategorizeAsync(stranger, "fremd", foreign);

        var client = await CreateGiroAsync(null);
        var fun = await CreateCategoryAsync(client, "Freizeit");
        var food = await CreateCategoryAsync(client, "Einkäufe");
        var other = await CreateCategoryAsync(client, "Sonstiges", food);
        await ImportAsync(client,
            [.. Enumerable.Range(1, 6).Select(day => Out($"0{day}.12.26", $"REWE Markt {day}", "-1", $"Brot {day}")),
            Out("01.10.26", "Rewe Süd", "-1", "Käse"), Out("09.12.26", "Rewerse GmbH", "-1", "Buch")]);
        foreach (var purpose in Enumerable.Range(1, 6).Select(day => $"Brot {day}").Append("Käse"))
        {
            await CategorizeAsync(client, purpose, food);
        }

        await CategorizeAsync(client, "Buch", fun);
        await ConfigureAsync(client, endpoint);
        endpoint.Respond = Answer(other, 90);
        // The first answer of the AI must not become an example for the second request.
        await ImportAsync(client, Out("11.12.26", "Rewe Süd", "-12,50", "Obst"));
        await WaitForEndAsync(client);
        await ImportAsync(client, In("12.12.26", "Rewe Süd", "3", "Pfand \"zurück\""));
        await WaitForEndAsync(client);

        Assert.Equal(2, endpoint.Requests.Count);
        Assert.Equal(["model", "messages"], endpoint.Requests[1].Body.EnumerateObject().Select(property => property.Name));
        Assert.Contains("""
            "transaction":{"counterparty":"Rewe Süd","purpose":"Obst","amount":12.50,"direction":"outgoing"}
            """, GetPrompt(endpoint, 0));
        var prompt = GetPrompt(endpoint, 1);
        // Without the purposes of the older transactions.
        var examples = string.Join(",", new[] { "Rewe Süd", "REWE Markt 6", "REWE Markt 5", "REWE Markt 4", "REWE Markt 3" }
            .Select(counterparty => $$"""{"counterparty":"{{counterparty}}","category":{{food}}}"""));
        Assert.Equal(
            $$"""{"transaction":{"counterparty":"Rewe Süd","purpose":"Pfand \"zurück\"","amount":3.00,"direction":"incoming"}"""
            + $$""","categories":[{"id":{{fun}},"name":"Freizeit","parent":null},{"id":{{food}},"name":"Einkäufe","parent":null},"""
            + $$"""{"id":{{other}},"name":"Sonstiges","parent":"Einkäufe"}],"examples":[{{examples}}]}""",
            prompt[prompt.IndexOf("{\"transaction\"", StringComparison.Ordinal)..]);
        // The IBANs of the account and the counterparty, the balance and the account's name.
        Assert.All([Iban, "DE89", "4711", "Giro"], secret => Assert.DoesNotContain(secret, prompt));
    }

    [Theory]
    [InlineData("Freizeit")]
    [InlineData("")]
    [InlineData("} {")]
    [InlineData("""{"category": ID}""")]
    [InlineData("""{"category": ID, "confidence": -1}""")]
    [InlineData("""{"category": ID, "confidence": 101}""")]
    [InlineData("""{"category": ID, "confidence": 0.9}""")]
    [InlineData("""{"category": ID, "confidence": "hoch"}""")]
    [InlineData("""{"category": null, "confidence": 90}""")]
    [InlineData("""{"category": "Freizeit", "confidence": 90}""")]
    [InlineData("""{"category": FOREIGN, "confidence": 90}""")]
    [InlineData("""{"category": ID, "confidence": 90""")]
    public async Task Unusable_answer_leaves_the_transaction_uncategorized_and_the_run_continues(string answer)
    {
        await using var endpoint = await FakeAiEndpoint.StartAsync();
        var foreign = await CreateCategoryAsync(await CreateGiroAsync(null), "Fremd");
        var client = await CreateGiroAsync(endpoint);
        var fun = await CreateCategoryAsync(client, "Freizeit");
        answer = answer.Replace("ID", $"{fun}").Replace("FOREIGN", $"{foreign}");
        endpoint.Respond = context => (endpoint.Requests.Count == 1 ? FakeAiEndpoint.Answer(answer) : Answer(fun, 100))(context);

        await ImportAsync(client, Out("10.12.26", "Zoo", "-9", "Tiere"), Out("10.12.26", "Kino", "-9", "Film"));

        Assert.Null(await WaitForEndAsync(client));
        Assert.Equal(["Tiere"], await PurposesAsync(client, "?uncategorized=true"));
        Assert.Equal(["Film"], await PurposesAsync(client, "?ai=true"));
    }

    [Theory]
    [InlineData("```json\n{\"category\": ID, \"confidence\": 0}\n```")]
    [InlineData("<think>Perhaps {\"category\": 1}?</think> {\"category\": ID, \"confidence\": 0}")]
    public async Task Answer_may_be_wrapped(string answer)
    {
        await using var endpoint = await FakeAiEndpoint.StartAsync();
        var client = await CreateGiroAsync(endpoint);
        var fun = await CreateCategoryAsync(client, "Freizeit");
        endpoint.Respond = FakeAiEndpoint.Answer(answer.Replace("ID", $"{fun}"));

        await ImportAsync(client, Out("10.12.26", "Zoo", "-9", "Tiere"));
        await WaitForEndAsync(client);

        Assert.Equal((fun, "Ai", 0, true), Describe((await ListAsync(client)).Single()));
    }

    [Theory]
    [InlineData("user")]
    [InlineData("category")]
    [InlineData("transfer")]
    [InlineData("account")]
    public async Task Change_made_while_the_ai_is_answering_wins(string change)
    {
        await using var endpoint = await FakeAiEndpoint.StartAsync();
        var (asked, release) = Block(endpoint);
        var client = await CreateGiroAsync(endpoint);
        var food = await CreateCategoryAsync(client, "Lebensmittel");
        var fun = await CreateCategoryAsync(client, "Freizeit");
        await ImportAsync(
            client, Row("10.12.26", "Gebucht", "Erika Beispiel", "Erika Beispiel", "Rate", "Ausgang", "-100", iban: Savings));
        await asked.WaitAsync(Patience, _cancellationToken);
        Assert.True((await GetStatusAsync(client)).Active);

        // These also show that the run does not hold the user's lock while it waits.
        switch (change)
        {
            case "user":
                await CategorizeAsync(client, "Rate", food);
                break;
            case "category":
                (await client.DeleteAsync($"/api/categories/{fun}", _cancellationToken)).EnsureSuccessStatusCode();
                break;
            case "transfer":
                await CreateAccountAsync(client, "Sparen", Savings);
                break;
            case "account":
                var accounts = await client.GetFromJsonAsync<JsonElement>("/api/accounts", _cancellationToken);
                var id = accounts.GetProperty("accounts")[0].GetProperty("id").GetInt32();
                (await client.DeleteAsync($"/api/accounts/{id}", _cancellationToken)).EnsureSuccessStatusCode();
                break;
        }

        release(Answer(fun, 90));

        Assert.Null(await WaitForEndAsync(client));
        var entries = await ListAsync(client);
        if (change == "account")
        {
            Assert.Empty(entries);
            return;
        }

        Assert.Equal(change == "transfer", entries.Single().TransferAccountName is not null);
        Assert.Equal(change == "user" ? (food, "User", null, false) : (null, null, null, false), Describe(entries.Single()));
    }

    [Fact]
    public async Task Failing_endpoint_stops_the_run_and_its_error_is_shown_until_a_run_succeeds()
    {
        await using var endpoint = await FakeAiEndpoint.StartAsync();
        endpoint.Respond = context =>
        {
            context.Response.StatusCode = 503;
            return Task.CompletedTask;
        };
        var client = await CreateGiroAsync(endpoint);
        var other = await CreateGiroAsync(null);
        var fun = await CreateCategoryAsync(client, "Freizeit");

        await ImportAsync(client, Out("10.12.26", "Zoo", "-9", "Tiere"), Out("10.12.26", "Kino", "-9", "Film"));

        Assert.Contains("503", await WaitForEndAsync(client));
        Assert.Single(endpoint.Requests);
        Assert.Equal(["Film", "Tiere"], await PurposesAsync(client, "?uncategorized=true"));
        Assert.Null((await GetStatusAsync(other)).Error);

        endpoint.Respond = Answer(fun, 90);
        (await StartAsync(client)).EnsureSuccessStatusCode();
        Assert.Null(await WaitForEndAsync(client));
        Assert.Equal(["Film", "Tiere"], await PurposesAsync(client, "?ai=true"));
    }

    [Fact]
    public async Task Without_ai_settings_an_import_shows_no_error_and_the_button_explains_what_is_missing()
    {
        var client = await CreateGiroAsync(null);
        await CreateCategoryAsync(client, "Freizeit");

        await ImportAsync(client, Out("10.12.26", "Zoo", "-9", "Tiere"));

        Assert.Null(await WaitForEndAsync(client));
        var response = await StartAsync(client);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("KI-Einstellungen", await response.Content.ReadAsStringAsync(_cancellationToken));
    }

    [Fact]
    public async Task Triggers_during_a_run_repeat_it_once_for_everything_still_uncategorized()
    {
        await using var endpoint = await FakeAiEndpoint.StartAsync();
        var (asked, release) = Block(endpoint);
        var client = await CreateGiroAsync(endpoint);
        await CreateCategoryAsync(client, "Freizeit");
        await ImportAsync(client, Out("10.12.26", "Zoo", "-9", "Tiere"), Out("10.12.26", "Kino", "-9", "Film"));
        await asked.WaitAsync(Patience, _cancellationToken);

        await Task.WhenAll(StartAsync(client), StartAsync(client));
        await ImportAsync(client, Out("11.12.26", "Bar", "-9", "Bier"));
        release(FakeAiEndpoint.Answer("OK"));
        await WaitForEndAsync(client);

        string[] purposes = ["Tiere", "Film", "Bier"];
        Assert.Equal(6, endpoint.Requests.Count);
        Assert.All(purposes.Concat(purposes).Index(), asked => Assert.Contains(asked.Item, GetPrompt(endpoint, asked.Index)));
    }

    [Fact]
    public async Task Trigger_during_a_run_includes_an_older_transaction_that_lost_its_category_meanwhile()
    {
        await using var endpoint = await FakeAiEndpoint.StartAsync();
        var (asked, release) = Block(endpoint);
        var client = await CreateGiroAsync(null);
        var fun = await CreateCategoryAsync(client, "Freizeit");
        await ImportAsync(client, Out("10.12.26", "Zoo", "-9", "Tiere"), Out("10.12.26", "Kino", "-9", "Film"));
        await CategorizeAsync(client, "Tiere", fun);
        await ConfigureAsync(client, endpoint);
        await StartAsync(client);
        await asked.WaitAsync(Patience, _cancellationToken);

        await CategorizeAsync(client, "Tiere", null);
        await StartAsync(client);
        release(Answer(fun, 90));

        Assert.Null(await WaitForEndAsync(client));
        Assert.Equal(["Film", "Tiere"], await PurposesAsync(client, "?ai=true"));
    }

    [Fact]
    public async Task Shutdown_ends_a_run_and_the_button_continues_it_after_the_restart()
    {
        await using var endpoint = await FakeAiEndpoint.StartAsync();
        var (asked, release) = Block(endpoint);
        await app.CreateLoggedInClientAsync();
        var name = Guid.NewGuid().ToString();
        await app.AddUserAsync(name);
        int fun;
        await using (var firstApp = app.WithWebHostBuilder(_ => { }))
        {
            var before = firstApp.CreateClient();
            await LogInAsync(before);
            await CreateAccountAsync(before, "Giro", Iban);
            await ConfigureAsync(before, endpoint);
            fun = await CreateCategoryAsync(before, "Freizeit");
            await ImportAsync(before, Out("10.12.26", "Zoo", "-9", "Tiere"));
            await asked.WaitAsync(Patience, _cancellationToken);

            await firstApp.DisposeAsync().AsTask().WaitAsync(Patience, _cancellationToken);
        }

        release(Answer(fun, 90));
        var client = app.CreateClient();
        await LogInAsync(client);
        Assert.Equal(["Tiere"], await PurposesAsync(client, "?uncategorized=true"));
        (await StartAsync(client)).EnsureSuccessStatusCode();
        Assert.Null(await WaitForEndAsync(client));
        Assert.Equal(["Tiere"], await PurposesAsync(client, "?ai=true"));

        async Task LogInAsync(HttpClient target) =>
            (await target.PostAsJsonAsync("/api/login", new { Name = name, AppFixture.Password }, _cancellationToken))
            .EnsureSuccessStatusCode();
    }

    /// <summary>Lets the endpoint wait with every answer until it is released with the response to give.</summary>
    private static (Task Asked, Action<Func<HttpContext, Task>> Release) Block(FakeAiEndpoint endpoint)
    {
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var released = new TaskCompletionSource<Func<HttpContext, Task>>(TaskCreationOptions.RunContinuationsAsynchronously);
        endpoint.Respond = async context =>
        {
            asked.TrySetResult();
            await (await released.Task.WaitAsync(context.RequestAborted))(context);
        };
        return (asked.Task, released.SetResult);
    }

    private static string GetPrompt(FakeAiEndpoint endpoint, int request) =>
        endpoint.Requests[request].Body.GetProperty("messages")[0].GetProperty("content").GetString()!;

    private static (int?, string?, int?, bool) Describe(Entry entry) =>
        (entry.CategoryId, entry.CategorizedBy, entry.Confidence, entry.Uncertain);

    private static Func<HttpContext, Task> Answer(int? category, int confidence) =>
        FakeAiEndpoint.Answer(JsonSerializer.Serialize(new { category, confidence }));

    private async Task<HttpClient> CreateGiroAsync(FakeAiEndpoint? endpoint)
    {
        var client = await app.LogInAsNewUserAsync();
        await CreateAccountAsync(client, "Giro", Iban);
        if (endpoint is not null)
        {
            await ConfigureAsync(client, endpoint);
        }

        return client;
    }

    private async Task ConfigureAsync(HttpClient client, FakeAiEndpoint endpoint, int threshold = 70) =>
        (await client.PutAsJsonAsync(
            "/api/ai-settings", new { endpoint.Url, Model = "m", ConfidenceThreshold = threshold }, _cancellationToken))
        .EnsureSuccessStatusCode();

    private async Task CreateAccountAsync(HttpClient client, string name, string iban) =>
        (await client.PostAsJsonAsync(
            "/api/accounts", new { Name = name, Iban = iban, Balance = 4711.42, BalanceDate = "2026-01-01" }, _cancellationToken))
        .EnsureSuccessStatusCode();

    private async Task ImportAsync(HttpClient client, params string[] rows)
    {
        using var form = new MultipartFormDataContent
        {
            { new ByteArrayContent(Create("20.12.2026", "0", rows)), "file", "umsaetze.csv" },
        };
        (await client.PostAsync("/api/import", form, _cancellationToken)).EnsureSuccessStatusCode();
    }

    private async Task<int> CreateCategoryAsync(HttpClient client, string name, int? parentId = null)
    {
        (await client.PostAsJsonAsync("/api/categories", new { name, parentId }, _cancellationToken)).EnsureSuccessStatusCode();
        // Names are not unique, so take the newest.
        return (await client.GetFromJsonAsync<Category[]>("/api/categories", _cancellationToken))!.Max(category => category.Id);
    }

    private async Task CategorizeAsync(HttpClient client, string purpose, int? categoryId)
    {
        var id = (await ListAsync(client)).Single(entry => entry.Purpose == purpose).Id;
        (await client.PutAsJsonAsync($"/api/transactions/{id}/category", new { categoryId }, _cancellationToken))
            .EnsureSuccessStatusCode();
    }

    private Task<HttpResponseMessage> StartAsync(HttpClient client) =>
        client.PostAsync("/api/ai-categorization", null, _cancellationToken);

    private async Task<Status> GetStatusAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<Status>("/api/ai-categorization", _cancellationToken))!;

    /// <summary>Waits until no run is active and returns the last error.</summary>
    private async Task<string?> WaitForEndAsync(HttpClient client)
    {
        for (var waited = TimeSpan.Zero; waited < Patience; waited += TimeSpan.FromMilliseconds(20))
        {
            if (await GetStatusAsync(client) is { Active: false } status)
            {
                return status.Error;
            }

            await Task.Delay(20, _cancellationToken);
        }

        throw new TimeoutException("The run did not end.");
    }

    private async Task<string[]> PurposesAsync(HttpClient client, string query) =>
        [.. (await ListAsync(client, query)).Select(entry => entry.Purpose).Order()];

    private async Task<Entry[]> ListAsync(HttpClient client, string query = "") =>
        (await client.GetFromJsonAsync<EntryList>($"/api/transactions{query}", _cancellationToken))!.Transactions;
}
