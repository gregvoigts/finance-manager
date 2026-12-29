using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using static FinanceManager.Tests.TestApi;
using static FinanceManager.Tests.TestStatement;

namespace FinanceManager.Tests;

/// <summary>Categories assigned in the background by the AI, which a local fake replaces.</summary>
/// <param name="app">The app under test.</param>
public class AiCategorizationTests(AppFixture app) : IClassFixture<AppFixture>
{
    private const string Savings = "DE75512108001245126199";

    /// <summary>How long to wait for something that happens in the background.</summary>
    private static readonly TimeSpan s_patience = TimeSpan.FromSeconds(20);

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    /// <summary>What the tests read of a transaction.</summary>
    /// <param name="Id">The id for its details.</param>
    /// <param name="TransferAccountName">The other own account of a transfer, otherwise null.</param>
    /// <param name="Purpose">The purpose, which the tests use as a name.</param>
    /// <param name="CategoryId">Null without a category.</param>
    /// <param name="CategorizedBy">User or Ai, null without a category.</param>
    /// <param name="Confidence">In percent, null unless the AI chose the category.</param>
    /// <param name="Uncertain">Whether the confidence is below the threshold.</param>
    private record Entry(
        int Id,
        string? TransferAccountName,
        string Purpose,
        int? CategoryId,
        string? CategorizedBy,
        int? Confidence,
        bool Uncertain);

    /// <summary>The transaction list.</summary>
    /// <param name="Transactions">The transactions of the first page.</param>
    /// <param name="Total">The number of transactions on all pages.</param>
    private record EntryList(Entry[] Transactions, int Total);

    /// <summary>The state of the categorization.</summary>
    /// <param name="Active">Whether a run is active.</param>
    /// <param name="Error">Why the last run failed.</param>
    /// <param name="Hint">What to change after unreadable answers in the last run.</param>
    private record Status(bool Active, string? Error, string? Hint);

    /// <summary>
    /// Checks that the AI categorizes what an import adds, that the list and the details mark its choices, uncertain
    /// ones by the current threshold, and that a choice of the user replaces them.
    /// </summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Import_lets_the_ai_categorize_and_the_list_marks_and_filters_its_choices()
    {
        await using FakeAiEndpoint endpoint = await FakeAiEndpoint.StartAsync();
        HttpClient client = await CreateGiroAsync(endpoint);
        int fun = await CreateCategoryAsync(client, "Freizeit");
        endpoint.Respond = context => Answer(fun, endpoint.Requests.Count == 1 ? 69 : 70)(context);

        await ImportAsync(client, Out("10.12.26", "Zoo", "-9", "Tiere"), Out("10.12.26", "Kino", "-9", "Film"));
        await WaitForEndAsync(client);
        endpoint.Respond = FakeAiEndpoint.Answer("OK");
        await ImportAsync(client, Out("10.12.26", "Bar", "-9", "Bier"), Out("10.12.26", "Amt", "-9", "Pass"));
        await WaitForEndAsync(client);
        await CategorizeAsync(client, "Bier", fun);

        Dictionary<string, Entry> entries = (await ListAsync(client)).ToDictionary(entry => entry.Purpose);
        Assert.Equal((fun, "Ai", 69, true), Describe(entries["Tiere"]));
        Assert.Equal((fun, "Ai", 70, false), Describe(entries["Film"]));
        Assert.Equal((fun, "User", null, false), Describe(entries["Bier"]));
        Assert.Equal((null, null, null, false), Describe(entries["Pass"]));
        foreach (Entry entry in entries.Values)
        {
            Entry? details = await client.GetFromJsonAsync<Entry>($"/api/transactions/{entry.Id}", _cancellationToken);
            Assert.Equal(Describe(entry), Describe(details!));
        }

        Assert.Equal(["Film", "Tiere"], await PurposesAsync(client, "?ai=true"));
        Assert.Equal(["Tiere"], await PurposesAsync(client, "?uncertain=true"));

        // The current threshold decides, also for earlier answers.
        await ConfigureAsync(client, endpoint, threshold: 71);
        Assert.Equal(["Film", "Tiere"], await PurposesAsync(client, "?uncertain=true"));

        await CategorizeAsync(client, "Film", fun);
        Entry film = (await ListAsync(client)).Single(entry => entry.Purpose == "Film");
        Assert.Equal((fun, "User", null, false), Describe(film));
        Assert.Equal(["Tiere"], await PurposesAsync(client, "?ai=true"));
    }

    /// <summary>
    /// Checks the exact data of a request: no other user's data, no AI choice as an example, and no internal ids, IBANs
    /// or account data.
    /// </summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Request_contains_the_transaction_the_categories_and_the_users_own_examples_only()
    {
        await using FakeAiEndpoint endpoint = await FakeAiEndpoint.StartAsync();
        HttpClient stranger = await CreateGiroAsync(null);
        int foreign = await CreateCategoryAsync(stranger, "Fremd");
        await ImportAsync(stranger, Out("10.12.26", "Rewe Nord", "-1", "fremd"));
        await CategorizeAsync(stranger, "fremd", foreign);

        HttpClient client = await CreateGiroAsync(null);
        int fun = await CreateCategoryAsync(client, "Freizeit");
        int food = await CreateCategoryAsync(client, "Einkäufe");
        int other = await CreateCategoryAsync(client, "Sonstiges", food);
        await ImportAsync(client,
            [.. Enumerable.Range(1, 6).Select(day => Out($"0{day}.12.26", $"REWE Markt {day}", "-1", $"Brot {day}")),
            Out("01.10.26", "Rewe Süd", "-1", "Käse"), Out("09.12.26", "Rewerse GmbH", "-1", "Buch")]);
        foreach (string purpose in Enumerable.Range(1, 6).Select(day => $"Brot {day}").Append("Käse"))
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
            {"number":1,"counterparty":"Rewe Süd","purpose":"Obst","amount":12.50,"direction":"outgoing"}
            """, GetPrompt(endpoint, 0));
        string prompt = GetPrompt(endpoint, 1);
        // Without the purposes of the older transactions.
        string examples = string.Join(
            ",",
            new[] { "Rewe Süd", "REWE Markt 6", "REWE Markt 5", "REWE Markt 4", "REWE Markt 3" }.Select(counterparty => $$"""{"counterparty":"{{counterparty}}","category":{{food}}}"""));
        Assert.Equal(
            """{"transactions":[{"number":1"""
            + ""","counterparty":"Rewe Süd","purpose":"Pfand \"zurück\"","amount":3.00,"direction":"incoming"}]"""
            + $$""","categories":[{"id":{{fun}},"name":"Freizeit","parent":null},{"id":{{food}},"name":"Einkäufe","parent":null},"""
            + $$"""{"id":{{other}},"name":"Sonstiges","parent":"Einkäufe"}],"examples":[{{examples}}]}""",
            prompt[prompt.IndexOf("{\"transactions\"", StringComparison.Ordinal)..]);
        // The IBANs of the account and the counterparty, the balance and the account's name.
        Assert.All([Iban, "DE89", "4711", "Giro"], secret => Assert.DoesNotContain(secret, prompt));
    }

    /// <summary>
    /// Checks that a request contains at most the configured number of examples, and that pairs of counterparty and
    /// category count once, however often the user made them.
    /// </summary>
    /// <param name="limit">The configured number of examples per transaction.</param>
    /// <param name="expected">The expected examples in order, each with the branch and the category.</param>
    /// <returns>A task that ends with the test.</returns>
    [Theory]
    [InlineData(0, "")]
    [InlineData(3, "Süd Freizeit,Süd Einkauf,Ost Einkauf")]
    [InlineData(100, "Süd Freizeit,Süd Einkauf,Ost Einkauf,West Einkauf")]
    public async Task Request_contains_at_most_the_configured_number_of_different_examples(int limit, string expected)
    {
        await using FakeAiEndpoint endpoint = await FakeAiEndpoint.StartAsync();
        HttpClient client = await CreateGiroAsync(null);
        int food = await CreateCategoryAsync(client, "Einkauf");
        int fun = await CreateCategoryAsync(client, "Freizeit");
        await ImportAsync(
            client,
            Out("01.12.26", "Rewe West", "-1", "1"),
            Out("02.12.26", "Rewe Süd", "-1", "2"),
            Out("03.12.26", "Rewe Süd", "-1", "3"),
            Out("04.12.26", "Rewe Süd", "-1", "4"),
            Out("05.12.26", "Rewe Ost", "-1", "5"),
            Out("06.12.26", "Rewe Ost", "-1", "6"));
        foreach (string purpose in (string[])["1", "2", "3", "5", "6"])
        {
            await CategorizeAsync(client, purpose, food);
        }

        await CategorizeAsync(client, "4", fun);
        await ConfigureAsync(client, endpoint, examples: limit);

        await ImportAsync(client, Out("10.12.26", "Rewe Süd", "-1", "Neu"));
        Assert.Null(await WaitForEndAsync(client));

        IEnumerable<string> examples = GetData(endpoint, 0).GetProperty("examples").EnumerateArray().Select(example =>
            $"{example.GetProperty("counterparty").GetString()!["Rewe ".Length..]} "
            + (example.GetProperty("category").GetInt32() == fun ? "Freizeit" : "Einkauf"));
        Assert.Equal(expected, string.Join(",", examples));
    }

    /// <summary>Checks that a run sends everything uncategorized in requests of the configured size.</summary>
    /// <param name="size">The configured number of transactions per request.</param>
    /// <param name="expected">The expected purposes, with a bar between requests.</param>
    /// <returns>A task that ends with the test.</returns>
    [Theory]
    [InlineData(1, "A|B|C|D|E")]
    [InlineData(2, "A,B|C,D|E")]
    [InlineData(5, "A,B,C,D,E")]
    [InlineData(int.MaxValue, "A,B,C,D,E")]
    public async Task Run_sends_all_transactions_in_numbered_requests_of_the_configured_size(int size, string expected)
    {
        await using FakeAiEndpoint endpoint = await FakeAiEndpoint.StartAsync();
        HttpClient client = await CreateGiroAsync(null);
        int fun = await CreateCategoryAsync(client, "Freizeit");
        int food = await CreateCategoryAsync(client, "Einkauf");
        await ConfigureAsync(client, endpoint, transactionsPerRequest: size);
        endpoint.Respond = FakeAiEndpoint.Answer(
            $"[{Item(5, fun, 95)}, {Item(4, fun, 94)}, {Item(3, fun, 93)}, {Item(2, food, 92)}, {Item(1, fun, 91)}]");

        await ImportAsync(
            client,
            [.. "ABCDE".Select((purpose, index) => Out("10.12.26", $"Laden {purpose}", $"-{index + 1}", $"{purpose}"))]);

        Assert.Null(await WaitForEndAsync(client));
        JsonElement[][] requests = [.. Enumerable.Range(0, endpoint.Requests.Count)
            .Select(request => GetData(endpoint, request).GetProperty("transactions").EnumerateArray().ToArray())];
        Assert.Equal(
            expected,
            string.Join("|", requests.Select(request =>
                string.Join(",", request.Select(transaction => transaction.GetProperty("purpose").GetString())))));
        Assert.All(requests, request => Assert.Equal(
            Enumerable.Range(1, request.Length),
            request.Select(transaction => transaction.GetProperty("number").GetInt32())));

        // Each transaction got the entry with its own number.
        Dictionary<string, Entry> entries = (await ListAsync(client)).ToDictionary(entry => entry.Purpose);
        Assert.All(requests.SelectMany(request => request), transaction =>
        {
            int number = transaction.GetProperty("number").GetInt32();
            Assert.Equal(
                (number == 2 ? food : fun, "Ai", 90 + number, false),
                Describe(entries[transaction.GetProperty("purpose").GetString()!]));
        });
    }

    /// <summary>
    /// Checks that each transaction gets its own examples up to the limit, and that a pair needed by several of them
    /// is sent once.
    /// </summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Transactions_of_a_request_share_one_list_of_examples_without_repeated_pairs()
    {
        await using FakeAiEndpoint endpoint = await FakeAiEndpoint.StartAsync();
        HttpClient client = await CreateGiroAsync(null);
        int food = await CreateCategoryAsync(client, "Einkauf");
        string[] known = ["Rewe Süd", "Rewe Ost", "Rewe West", "Aral Süd"];
        await ImportAsync(
            client,
            [.. known.Select((counterparty, index) => Out($"0{index + 1}.12.26", counterparty, "-1", counterparty))]);
        foreach (string purpose in known)
        {
            await CategorizeAsync(client, purpose, food);
        }

        await ConfigureAsync(client, endpoint, examples: 2, transactionsPerRequest: 10);
        await ImportAsync(
            client,
            Out("10.12.26", "Rewe Süd", "-1", "1"),
            Out("10.12.26", "Rewe Ost", "-1", "2"),
            Out("10.12.26", "Aral Nord", "-1", "3"),
            Out("10.12.26", "Rewe Süd", "-1", "4"));
        await WaitForEndAsync(client);

        Assert.Single(endpoint.Requests);
        // Rewe Süd needs itself and the newest other branch, Rewe Ost itself and the newest other branch.
        Assert.Equal(
            ["Rewe Süd", "Rewe West", "Rewe Ost", "Aral Süd"],
            GetData(endpoint, 0).GetProperty("examples").EnumerateArray()
                .Select(example => example.GetProperty("counterparty").GetString()));
    }

    /// <summary>Checks that changes of the settings and categories during a run affect its next request.</summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Settings_and_categories_are_read_again_for_each_request()
    {
        await using FakeAiEndpoint endpoint = await FakeAiEndpoint.StartAsync();
        (Task asked, Action<Func<HttpContext, Task>> release) = Block(endpoint);
        HttpClient client = await CreateGiroAsync(endpoint);
        await CreateCategoryAsync(client, "Freizeit");
        await ImportAsync(client, [.. "ABC".Select(purpose => Out("10.12.26", "Zoo", "-9", $"{purpose}"))]);
        await asked.WaitAsync(s_patience, _cancellationToken);

        await ConfigureAsync(client, endpoint, transactionsPerRequest: 2);
        int added = await CreateCategoryAsync(client, "Tiere");
        release(FakeAiEndpoint.Answer($"[{Item(1, added, 90)}, {Item(2, added, 90)}]"));

        Assert.Null(await WaitForEndAsync(client));
        Assert.Equal(2, endpoint.Requests.Count);
        Assert.Equal(2, GetData(endpoint, 1).GetProperty("transactions").GetArrayLength());
        // The first request did not offer the new category.
        Assert.Equal(["A"], await PurposesAsync(client, "?uncategorized=true"));
        Assert.Equal(["B", "C"], await PurposesAsync(client, "?ai=true"));
    }

    /// <summary>
    /// Checks that an entry the app cannot use assigns nothing, without spoiling the others and without a hint.
    /// </summary>
    /// <param name="entries">The entries besides the valid one for the first transaction.</param>
    /// <returns>A task that ends with the test.</returns>
    [Theory]
    [InlineData("")]
    [InlineData(""", {"transaction": 2}""")]
    [InlineData(""", {"transaction": 2, "category": ID}""")]
    [InlineData(""", {"transaction": 2, "category": ID, "confidence": -1}""")]
    [InlineData(""", {"transaction": 2, "category": ID, "confidence": 101}""")]
    [InlineData(""", {"transaction": 2, "category": ID, "confidence": 0.9}""")]
    [InlineData(""", {"transaction": 2, "category": ID, "confidence": "hoch"}""")]
    [InlineData(""", {"transaction": 2, "category": null, "confidence": 90}""")]
    [InlineData(""", {"transaction": 2, "category": "Freizeit", "confidence": 90}""")]
    [InlineData(""", {"transaction": 2, "category": FOREIGN, "confidence": 90}""")]
    [InlineData(""", {"category": ID, "confidence": 90}""")]
    [InlineData(""", {"transaction": "\ud800", "category": ID, "confidence": 90}""")]
    [InlineData(""", {"transaction": 0, "category": ID, "confidence": 90}""")]
    [InlineData(""", {"transaction": 3, "category": ID, "confidence": 90}""")]
    [InlineData(""", {"transaction": 2, "category": ID, "confidence": 90}, {"transaction": 2, "category": ID, "confidence": 9}""")]
    [InlineData(""", {"transaction": 2, "category": ID, "confidence": 90}, {"transaction": 2, "category": "?"}""")]
    [InlineData(", 2, null, [{}]")]
    [InlineData(""", {"transaction": 2, "category": ID, "confidence": 90""")]
    [InlineData(""", {"transaction": 2, "category": Freizeit, "confidence": 90}""")]
    public async Task Unusable_entry_assigns_nothing_and_the_valid_one_is_saved(string entries)
    {
        await using FakeAiEndpoint endpoint = await FakeAiEndpoint.StartAsync();
        int foreign = await CreateCategoryAsync(await CreateGiroAsync(null), "Fremd");
        HttpClient client = await CreateGiroAsync(null);
        int fun = await CreateCategoryAsync(client, "Freizeit");
        await ConfigureAsync(client, endpoint, transactionsPerRequest: 2);
        entries = entries.Replace("ID", $"{fun}").Replace("FOREIGN", $"{foreign}");
        endpoint.Respond = FakeAiEndpoint.Answer($"[{Item(1, fun, 90)}{entries}]");

        await ImportAsync(client, Out("10.12.26", "Zoo", "-9", "Tiere"), Out("10.12.26", "Kino", "-9", "Film"));

        Assert.Null(await WaitForEndAsync(client));
        Assert.Null((await GetStatusAsync(client)).Hint);
        Assert.Single(endpoint.Requests);
        Assert.Equal(["Tiere"], await PurposesAsync(client, "?ai=true"));
        Assert.Equal(["Film"], await PurposesAsync(client, "?uncategorized=true"));
    }

    /// <summary>
    /// Checks that a run continues after an answer without a list and then shows what to change, until a run
    /// has only readable answers.
    /// </summary>
    /// <param name="answer">The unreadable answer, or null if the model gives none.</param>
    /// <param name="size">The configured number of transactions per request.</param>
    /// <param name="expected">A part of the expected hint, or null if the answer is an empty but readable list.</param>
    /// <returns>A task that ends with the test.</returns>
    [Theory]
    [InlineData("Freizeit", 2, "weniger Umsätze pro Anfrage")]
    [InlineData("Freizeit", 1, "anderes Modell")]
    [InlineData("", 1, "anderes Modell")]
    [InlineData(null, 1, "anderes Modell")]
    [InlineData("] [", 1, "anderes Modell")]
    [InlineData("[1]", 1, "anderes Modell")]
    [InlineData("""[{"transaction": 1, "category": ID""", 1, "anderes Modell")]
    [InlineData("""[{"transaction": 1, "tags": [], "category": ID""", 1, "anderes Modell")]
    [InlineData("""{"transaction": 1, "category": ID, "confidence": 90}""", 1, "anderes Modell")]
    [InlineData("[]", 1, null)]
    public async Task Unreadable_answer_does_not_stop_the_run_and_leaves_a_hint(
        string? answer, int size, string? expected)
    {
        await using FakeAiEndpoint endpoint = await FakeAiEndpoint.StartAsync();
        HttpClient client = await CreateGiroAsync(null);
        int fun = await CreateCategoryAsync(client, "Freizeit");
        await ConfigureAsync(client, endpoint, transactionsPerRequest: size);
        answer = answer?.Replace("ID", $"{fun}");
        endpoint.Respond = context =>
            (endpoint.Requests.Count == 1 ? FakeAiEndpoint.Answer(answer) : Answer(fun, 100))(context);

        await ImportAsync(
            client, [.. "ABC"[..(size + 1)].Select(purpose => Out("10.12.26", "Zoo", "-9", $"{purpose}"))]);

        Assert.Null(await WaitForEndAsync(client));
        string? hint = (await GetStatusAsync(client)).Hint;
        Assert.Equal(expected is null, hint is null);
        Assert.Contains(expected ?? "", hint ?? "");
        Assert.Equal(2, endpoint.Requests.Count);
        Assert.Equal([size == 1 ? "B" : "C"], await PurposesAsync(client, "?ai=true"));

        (await StartAsync(client)).EnsureSuccessStatusCode();
        Assert.Null(await WaitForEndAsync(client));
        Assert.Null((await GetStatusAsync(client)).Hint);
    }

    /// <summary>Checks that something malformed in the list does not cost the entries after it.</summary>
    /// <param name="malformed">What stands between the entries for the first and the third transaction.</param>
    /// <returns>A task that ends with the test.</returns>
    [Theory]
    [InlineData(""", {"transaction": 2 "category": ID, "confidence": 90},""")]
    [InlineData(""", {"transaction": 2, "category: ID, "confidence": 90},""")]
    [InlineData(""", {"transaction": 2, "category": ID, "confidence": "90},""")]
    [InlineData(""", {"transaction": 2, "category": ID, """)]
    [InlineData(""", {"transaction": 2, "alternatives": [{"id": 1}] "category": ID},""")]
    [InlineData(", // Transaction 2 fits [1] or nothing.\n")]
    [InlineData(" ")]
    public async Task Entries_after_a_malformed_one_are_saved(string malformed)
    {
        await using FakeAiEndpoint endpoint = await FakeAiEndpoint.StartAsync();
        HttpClient client = await CreateGiroAsync(null);
        int fun = await CreateCategoryAsync(client, "Freizeit");
        await ConfigureAsync(client, endpoint, transactionsPerRequest: 3);
        malformed = malformed.Replace("ID", $"{fun}");
        endpoint.Respond = FakeAiEndpoint.Answer($"[{Item(1, fun, 90)}{malformed}{Item(3, fun, 90)}]");

        await ImportAsync(client, [.. "ABC".Select(purpose => Out("10.12.26", "Zoo", "-9", $"{purpose}"))]);

        Assert.Null(await WaitForEndAsync(client));
        Assert.Equal(["A", "C"], await PurposesAsync(client, "?ai=true"));
    }

    /// <summary>Checks that an answer made to be expensive to read does not hold up the run.</summary>
    /// <param name="repeated">What the answer repeats before the entries.</param>
    /// <returns>A task that ends with the test.</returns>
    [Theory]
    [InlineData("[")]
    [InlineData("{")]
    [InlineData("[{\"")]
    [InlineData("[{\"a\":")]
    [InlineData("[{},")]
    public async Task Long_malformed_answer_is_read_in_reasonable_time(string repeated)
    {
        await using FakeAiEndpoint endpoint = await FakeAiEndpoint.StartAsync();
        HttpClient client = await CreateGiroAsync(endpoint);
        int fun = await CreateCategoryAsync(client, "Freizeit");
        endpoint.Respond = FakeAiEndpoint.Answer(
            $"[{string.Concat(Enumerable.Repeat(repeated, 200_000))} [{Item(1, fun, 90)}]");

        await ImportAsync(client, Out("10.12.26", "Zoo", "-9", "Tiere"));

        Assert.Null(await WaitForEndAsync(client));
        Assert.Equal(["Tiere"], await PurposesAsync(client, "?ai=true"));
    }

    /// <summary>Checks that the entries are found among code fences, reasoning and an enclosing object.</summary>
    /// <param name="answer">The answer, with ID in place of the category.</param>
    /// <returns>A task that ends with the test.</returns>
    [Theory]
    [InlineData("```json\n[ENTRY]\n```")]
    [InlineData("<think>Perhaps [{\"transaction\": 1, \"category\": 1}] or [1, [?</think> [ENTRY]")]
    [InlineData("[ENTRY]\n\nI chose the category by the name [1]. Alternatives: []")]
    [InlineData("{\"transactions\": [ENTRY]}")]
    [InlineData("[ENTRY]\n\nCategories used: [{\"id\": 3, \"name\": \"x\"}]")]
    [InlineData("[ENTRY, {\"transaction\": 2, \"alternatives\": [{\"id\": 3}], \"conf")]
    [InlineData("[ENTRY, {\"transaction\": 2, \"alternative\": {\"transaction\": 1}, \"conf")]
    public async Task Answer_may_be_wrapped(string answer)
    {
        await using FakeAiEndpoint endpoint = await FakeAiEndpoint.StartAsync();
        HttpClient client = await CreateGiroAsync(endpoint);
        int fun = await CreateCategoryAsync(client, "Freizeit");
        endpoint.Respond = FakeAiEndpoint.Answer(answer.Replace("ENTRY", Item(1, fun, 0)));

        await ImportAsync(client, Out("10.12.26", "Zoo", "-9", "Tiere"));
        await WaitForEndAsync(client);

        Assert.Equal((fun, "Ai", 0, true), Describe((await ListAsync(client)).Single()));
    }

    /// <summary>Checks that a choice made during a request stays, and that the other answers are saved.</summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Change_made_during_a_request_affects_only_that_transaction()
    {
        await using FakeAiEndpoint endpoint = await FakeAiEndpoint.StartAsync();
        (Task asked, Action<Func<HttpContext, Task>> release) = Block(endpoint);
        HttpClient client = await CreateGiroAsync(null);
        int food = await CreateCategoryAsync(client, "Lebensmittel");
        int fun = await CreateCategoryAsync(client, "Freizeit");
        await ConfigureAsync(client, endpoint, transactionsPerRequest: 3);
        await ImportAsync(client, [.. "ABC".Select(purpose => Out("10.12.26", "Zoo", "-9", $"{purpose}"))]);
        await asked.WaitAsync(s_patience, _cancellationToken);

        await CategorizeAsync(client, "B", food);
        release(FakeAiEndpoint.Answer($"[{Item(1, fun, 90)}, {Item(2, fun, 90)}, {Item(3, fun, 90)}]"));

        Assert.Null(await WaitForEndAsync(client));
        Dictionary<string, Entry> entries = (await ListAsync(client)).ToDictionary(entry => entry.Purpose);
        Assert.Equal((fun, "Ai", 90, false), Describe(entries["A"]));
        Assert.Equal((food, "User", null, false), Describe(entries["B"]));
        Assert.Equal((fun, "Ai", 90, false), Describe(entries["C"]));
    }

    /// <summary>Checks that an answer is dropped if its transaction or category changed meanwhile.</summary>
    /// <param name="change">What changes during the request.</param>
    /// <returns>A task that ends with the test.</returns>
    [Theory]
    [InlineData("user")]
    [InlineData("category")]
    [InlineData("transfer")]
    [InlineData("account")]
    public async Task Change_made_while_the_ai_is_answering_wins(string change)
    {
        await using FakeAiEndpoint endpoint = await FakeAiEndpoint.StartAsync();
        (Task asked, Action<Func<HttpContext, Task>> release) = Block(endpoint);
        HttpClient client = await CreateGiroAsync(endpoint);
        int food = await CreateCategoryAsync(client, "Lebensmittel");
        int fun = await CreateCategoryAsync(client, "Freizeit");
        await ImportAsync(
            client, Row("10.12.26", "Gebucht", "Erika Beispiel", "Erika Beispiel", "Rate", "Ausgang", "-100", iban: Savings));
        await asked.WaitAsync(s_patience, _cancellationToken);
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
                JsonElement accounts = await client.GetFromJsonAsync<JsonElement>("/api/accounts", _cancellationToken);
                int id = accounts.GetProperty("accounts")[0].GetProperty("id").GetInt32();
                (await client.DeleteAsync($"/api/accounts/{id}", _cancellationToken)).EnsureSuccessStatusCode();
                break;
        }

        release(Answer(fun, 90));

        Assert.Null(await WaitForEndAsync(client));
        Entry[] entries = await ListAsync(client);
        if (change == "account")
        {
            Assert.Empty(entries);
            return;
        }

        Assert.Equal(change == "transfer", entries.Single().TransferAccountName is not null);
        Assert.Equal(change == "user" ? (food, "User", null, false) : (null, null, null, false), Describe(entries.Single()));
    }

    /// <summary>Checks that an error status ends the run, and that only its user sees it, until a run succeeds.</summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Failing_endpoint_stops_the_run_and_its_error_is_shown_until_a_run_succeeds()
    {
        await using FakeAiEndpoint endpoint = await FakeAiEndpoint.StartAsync();
        endpoint.Respond = context =>
        {
            context.Response.StatusCode = 503;
            return Task.CompletedTask;
        };
        HttpClient client = await CreateGiroAsync(endpoint);
        HttpClient other = await CreateGiroAsync(null);
        int fun = await CreateCategoryAsync(client, "Freizeit");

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

    /// <summary>Checks that a run ends with an explanation when an answer takes longer than the time limit.</summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Answer_that_exceeds_the_time_limit_stops_the_run()
    {
        await using FakeAiEndpoint endpoint = await FakeAiEndpoint.StartAsync();
        endpoint.Respond = context => Task.Delay(Timeout.Infinite, context.RequestAborted);
        await using WebApplicationFactory<Program> fastApp = app.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(new FastTimers())));
        await app.CreateLoggedInClientAsync();
        var name = Guid.NewGuid().ToString();
        await app.AddUserAsync(name);
        HttpClient client = fastApp.CreateClient();
        (await client.PostAsJsonAsync("/api/login", new { Name = name, AppFixture.Password }, _cancellationToken))
            .EnsureSuccessStatusCode();
        await CreateAccountAsync(client, "Giro", Iban);
        await ConfigureAsync(client, endpoint);
        await CreateCategoryAsync(client, "Freizeit");

        await ImportAsync(client, Out("10.12.26", "Zoo", "-9", "Tiere"), Out("10.12.26", "Kino", "-9", "Film"));

        Assert.Contains("Zeitlimit", await WaitForEndAsync(client));
        Assert.Single(endpoint.Requests);
    }

    /// <summary>Checks that only a run the user asked for complains about missing AI settings.</summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Without_ai_settings_an_import_shows_no_error_and_the_button_explains_what_is_missing()
    {
        HttpClient client = await CreateGiroAsync(null);
        await CreateCategoryAsync(client, "Freizeit");

        await ImportAsync(client, Out("10.12.26", "Zoo", "-9", "Tiere"));

        Assert.Null(await WaitForEndAsync(client));
        HttpResponseMessage response = await StartAsync(client);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("KI-Einstellungen", await response.Content.ReadAsStringAsync(_cancellationToken));
    }

    /// <summary>Checks that several triggers during a run cause a single repetition.</summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Triggers_during_a_run_repeat_it_once_for_everything_still_uncategorized()
    {
        await using FakeAiEndpoint endpoint = await FakeAiEndpoint.StartAsync();
        (Task asked, Action<Func<HttpContext, Task>> release) = Block(endpoint);
        HttpClient client = await CreateGiroAsync(endpoint);
        await CreateCategoryAsync(client, "Freizeit");
        await ImportAsync(client, Out("10.12.26", "Zoo", "-9", "Tiere"), Out("10.12.26", "Kino", "-9", "Film"));
        await asked.WaitAsync(s_patience, _cancellationToken);

        await Task.WhenAll(StartAsync(client), StartAsync(client));
        await ImportAsync(client, Out("11.12.26", "Bar", "-9", "Bier"));
        release(FakeAiEndpoint.Answer("OK"));
        await WaitForEndAsync(client);

        string[] purposes = ["Tiere", "Film", "Bier"];
        Assert.Equal(6, endpoint.Requests.Count);
        Assert.All(purposes.Concat(purposes).Index(), asked => Assert.Contains(asked.Item, GetPrompt(endpoint, asked.Index)));
    }

    /// <summary>Checks that a repetition starts again at the oldest transaction.</summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Trigger_during_a_run_includes_an_older_transaction_that_lost_its_category_meanwhile()
    {
        await using FakeAiEndpoint endpoint = await FakeAiEndpoint.StartAsync();
        (Task asked, Action<Func<HttpContext, Task>> release) = Block(endpoint);
        HttpClient client = await CreateGiroAsync(null);
        int fun = await CreateCategoryAsync(client, "Freizeit");
        await ImportAsync(client, Out("10.12.26", "Zoo", "-9", "Tiere"), Out("10.12.26", "Kino", "-9", "Film"));
        await CategorizeAsync(client, "Tiere", fun);
        await ConfigureAsync(client, endpoint);
        await StartAsync(client);
        await asked.WaitAsync(s_patience, _cancellationToken);

        await CategorizeAsync(client, "Tiere", null);
        await StartAsync(client);
        release(Answer(fun, 90));

        Assert.Null(await WaitForEndAsync(client));
        Assert.Equal(["Film", "Tiere"], await PurposesAsync(client, "?ai=true"));
    }

    /// <summary>Checks that a waiting run does not delay the shutdown and that nothing is lost.</summary>
    /// <returns>A task that ends with the test.</returns>
    [Fact]
    public async Task Shutdown_ends_a_run_and_the_button_continues_it_after_the_restart()
    {
        await using FakeAiEndpoint endpoint = await FakeAiEndpoint.StartAsync();
        (Task asked, Action<Func<HttpContext, Task>> release) = Block(endpoint);
        await app.CreateLoggedInClientAsync();
        var name = Guid.NewGuid().ToString();
        await app.AddUserAsync(name);
        int fun;
        await using (WebApplicationFactory<Program> firstApp = app.WithWebHostBuilder(_ => { }))
        {
            HttpClient before = firstApp.CreateClient();
            await LogInAsync(before);
            await CreateAccountAsync(before, "Giro", Iban);
            await ConfigureAsync(before, endpoint);
            fun = await CreateCategoryAsync(before, "Freizeit");
            await ImportAsync(before, Out("10.12.26", "Zoo", "-9", "Tiere"));
            await asked.WaitAsync(s_patience, _cancellationToken);

            await firstApp.DisposeAsync().AsTask().WaitAsync(s_patience, _cancellationToken);
        }

        release(Answer(fun, 90));
        HttpClient client = app.CreateClient();
        await LogInAsync(client);
        Assert.Equal(["Tiere"], await PurposesAsync(client, "?uncategorized=true"));
        (await StartAsync(client)).EnsureSuccessStatusCode();
        Assert.Null(await WaitForEndAsync(client));
        Assert.Equal(["Tiere"], await PurposesAsync(client, "?ai=true"));

        // Logs in to either instance of the app.
        async Task LogInAsync(HttpClient target) =>
            (await target.PostAsJsonAsync("/api/login", new { Name = name, AppFixture.Password }, _cancellationToken))
            .EnsureSuccessStatusCode();
    }

    /// <summary>Lets the endpoint wait with every answer until it is released with the response to give.</summary>
    /// <param name="endpoint">The fake to block.</param>
    /// <returns>A task that ends with the first request, and the method that releases all requests.</returns>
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

    /// <summary>Returns the whole prompt of a request.</summary>
    /// <param name="endpoint">The fake that received the request.</param>
    /// <param name="request">The index of the request.</param>
    /// <returns>The only message.</returns>
    private static string GetPrompt(FakeAiEndpoint endpoint, int request) =>
        endpoint.Requests[request].Body.GetProperty("messages")[0].GetProperty("content").GetString()!;

    /// <summary>Reads the data that ends the prompt of a request.</summary>
    /// <param name="endpoint">The fake that received the request.</param>
    /// <param name="request">The index of the request.</param>
    /// <returns>The object with the transactions, categories and examples.</returns>
    private static JsonElement GetData(FakeAiEndpoint endpoint, int request)
    {
        string prompt = GetPrompt(endpoint, request);
        return JsonSerializer.Deserialize<JsonElement>(
            prompt[prompt.IndexOf("{\"transactions\"", StringComparison.Ordinal)..]);
    }

    /// <summary>Picks what the categorization of a transaction consists of.</summary>
    /// <param name="entry">The transaction.</param>
    /// <returns>The category, who chose it, the confidence and whether it is uncertain.</returns>
    private static (int?, string?, int?, bool) Describe(Entry entry) =>
        (entry.CategoryId, entry.CategorizedBy, entry.Confidence, entry.Uncertain);

    /// <summary>Writes an entry of an answer.</summary>
    /// <param name="transaction">The number of the transaction within the request.</param>
    /// <param name="category">The id of the chosen category.</param>
    /// <param name="confidence">In percent.</param>
    /// <returns>The entry as JSON.</returns>
    private static string Item(int transaction, int category, int confidence) =>
        JsonSerializer.Serialize(new { transaction, category, confidence });

    /// <summary>Creates a response that categorizes only the first transaction of a request.</summary>
    /// <param name="category">The id of the chosen category.</param>
    /// <param name="confidence">In percent.</param>
    /// <returns>Writes the response.</returns>
    private static Func<HttpContext, Task> Answer(int category, int confidence) =>
        FakeAiEndpoint.Answer($"[{Item(1, category, confidence)}]");

    /// <summary>Creates a user with an account.</summary>
    /// <param name="endpoint">The fake AI service to configure, or null for a user without AI settings.</param>
    /// <returns>A client logged in as that user.</returns>
    private async Task<HttpClient> CreateGiroAsync(FakeAiEndpoint? endpoint)
    {
        HttpClient client = await app.LogInAsNewUserAsync();
        await CreateAccountAsync(client, "Giro", Iban, 4711.42m);
        if (endpoint is not null)
        {
            await ConfigureAsync(client, endpoint);
        }

        return client;
    }

    /// <summary>Saves AI settings, after which imports start a run.</summary>
    /// <param name="client">The client of the user whose settings to save.</param>
    /// <param name="endpoint">The fake AI service to use.</param>
    /// <param name="threshold">The confidence in percent below which a categorization is uncertain.</param>
    /// <param name="examples">The number of examples per transaction.</param>
    /// <param name="transactionsPerRequest">The number of transactions per request.</param>
    /// <returns>A task that ends when the settings are saved.</returns>
    private async Task ConfigureAsync(
        HttpClient client,
        FakeAiEndpoint endpoint,
        int threshold = 70,
        int examples = 5,
        int transactionsPerRequest = 1) =>
        (await client.PutAsJsonAsync(
            "/api/ai-settings",
            new
            {
                endpoint.Url,
                Model = "m",
                ConfidenceThreshold = threshold,
                ExamplesPerTransaction = examples,
                TransactionsPerRequest = transactionsPerRequest,
            },
            _cancellationToken))
        .EnsureSuccessStatusCode();

    /// <summary>Imports a statement into the account, which starts a run if the AI is configured.</summary>
    /// <param name="client">The client of the user.</param>
    /// <param name="rows">The rows of the statement. Their order determines the order of the ids.</param>
    /// <returns>A task that ends with the import, but not with the run.</returns>
    private static Task ImportAsync(HttpClient client, params string[] rows) =>
        TestApi.ImportAsync(client, Create("20.12.2026", "0", rows));

    /// <summary>Starts a run as the button does.</summary>
    /// <param name="client">The client of the user.</param>
    /// <returns>The response.</returns>
    private Task<HttpResponseMessage> StartAsync(HttpClient client) =>
        client.PostAsync("/api/ai-categorization", null, _cancellationToken);

    /// <summary>Reads the state of the categorization.</summary>
    /// <param name="client">The client of the user.</param>
    /// <returns>The state.</returns>
    private async Task<Status> GetStatusAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<Status>("/api/ai-categorization", _cancellationToken))!;

    /// <summary>Waits until no run is active and returns the last error.</summary>
    /// <param name="client">The client of the user.</param>
    /// <returns>The error, or null if the last run did not fail.</returns>
    /// <exception cref="TimeoutException">The run took too long.</exception>
    private async Task<string?> WaitForEndAsync(HttpClient client)
    {
        for (TimeSpan waited = TimeSpan.Zero; waited < s_patience; waited += TimeSpan.FromMilliseconds(20))
        {
            if (await GetStatusAsync(client) is { Active: false } status)
            {
                return status.Error;
            }

            await Task.Delay(20, _cancellationToken);
        }

        throw new TimeoutException("The run did not end.");
    }

    /// <summary>Lists the purposes of some transactions.</summary>
    /// <param name="client">The client of the user.</param>
    /// <param name="query">The filter as a query string.</param>
    /// <returns>The purposes in alphabetical order.</returns>
    private async Task<string[]> PurposesAsync(HttpClient client, string query) =>
        [.. (await ListAsync(client, query)).Select(entry => entry.Purpose).Order()];

    /// <summary>Lists transactions.</summary>
    /// <param name="client">The client of the user.</param>
    /// <param name="query">The filter as a query string, empty for all.</param>
    /// <returns>The transactions in the order of the app.</returns>
    private async Task<Entry[]> ListAsync(HttpClient client, string query = "") =>
        (await client.GetFromJsonAsync<EntryList>($"/api/transactions{query}", _cancellationToken))!.Transactions;
}
