using System.Net.Http.Json;

namespace FinanceManager.Tests;

/// <summary>Requests that many tests need. All but the Post and Put ones fail if the app refuses them.</summary>
public static class TestApi
{
    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    private record Category(int Id);

    private record Entry(int Id, string Purpose);

    private record EntryList(Entry[] Transactions);

    /// <summary>Without an account name, a statement of an unknown account is not imported.</summary>
    public static async Task<HttpResponseMessage> PostStatementAsync(HttpClient client, byte[] file, string? accountName = null)
    {
        using var form = new MultipartFormDataContent { { new ByteArrayContent(file), "file", "umsaetze.csv" } };
        if (accountName is not null)
        {
            form.Add(new StringContent(accountName), "accountName");
        }

        return await client.PostAsync("/api/import", form, CancellationToken);
    }

    public static async Task ImportAsync(HttpClient client, byte[] file, string? accountName = null) =>
        (await PostStatementAsync(client, file, accountName)).EnsureSuccessStatusCode();

    /// <summary>Returns the parts of the summary that <typeparamref name="T"/> names.</summary>
    public static async Task<T> ImportAsync<T>(HttpClient client, byte[] file, string? accountName = null)
    {
        var response = await PostStatementAsync(client, file, accountName);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>(CancellationToken))!;
    }

    public static Task<HttpResponseMessage> PostAccountAsync(
        HttpClient client, string? name, string? iban, decimal? balance, string? balanceDate) =>
        client.PostAsJsonAsync("/api/accounts", new { name, iban, balance, balanceDate }, CancellationToken);

    public static async Task CreateAccountAsync(
        HttpClient client, string name, string? iban, decimal balance = 0, string balanceDate = "2026-01-01") =>
        (await PostAccountAsync(client, name, iban, balance, balanceDate)).EnsureSuccessStatusCode();

    /// <summary>Asks to add an IBAN to an account.</summary>
    /// <param name="client">The user's client.</param>
    /// <param name="accountId">The number of the account.</param>
    /// <param name="iban">The IBAN as typed.</param>
    /// <returns>The answer, which can be a refusal.</returns>
    public static Task<HttpResponseMessage> PostIbanAsync(HttpClient client, int accountId, string? iban) =>
        client.PostAsJsonAsync($"/api/accounts/{accountId}/ibans", new { iban }, CancellationToken);

    /// <summary>Asks to remove an IBAN from an account.</summary>
    /// <param name="client">The user's client.</param>
    /// <param name="accountId">The number of the account.</param>
    /// <param name="iban">The IBAN in any spelling.</param>
    /// <returns>The answer, which can be a refusal.</returns>
    public static Task<HttpResponseMessage> DeleteIbanAsync(HttpClient client, int accountId, string iban) =>
        client.DeleteAsync($"/api/accounts/{accountId}/ibans/{Uri.EscapeDataString(iban)}", CancellationToken);

    public static Task<HttpResponseMessage> PostBalanceAsync(HttpClient client, int accountId, decimal balance, string balanceDate) =>
        client.PostAsJsonAsync($"/api/accounts/{accountId}/balances", new { balance, balanceDate }, CancellationToken);

    /// <summary>Creates a category.</summary>
    /// <param name="client">The user's client.</param>
    /// <param name="name">The name, which does not have to be unique.</param>
    /// <param name="parentId">The id of the parent, or null for the top level.</param>
    /// <param name="icon">The name of the icon.</param>
    /// <returns>The id of the new category.</returns>
    public static async Task<int> CreateCategoryAsync(
        HttpClient client, string name, int? parentId = null, string icon = "tag")
    {
        HttpResponseMessage response = await client.PostAsJsonAsync(
            "/api/categories", new { name, parentId, icon }, CancellationToken);
        response.EnsureSuccessStatusCode();
        // Names are not unique, so take the newest.
        Category[]? categories = await client.GetFromJsonAsync<Category[]>("/api/categories", CancellationToken);
        return categories!.Max(category => category.Id);
    }

    public static Task<HttpResponseMessage> PutCategoryAsync(HttpClient client, int transactionId, int? categoryId) =>
        client.PutAsJsonAsync($"/api/transactions/{transactionId}/category", new { categoryId }, CancellationToken);

    /// <summary>Purposes must be unique within a test.</summary>
    public static async Task CategorizeAsync(HttpClient client, string purpose, int? categoryId)
    {
        var list = await client.GetFromJsonAsync<EntryList>("/api/transactions", CancellationToken);
        var id = list!.Transactions.Single(entry => entry.Purpose == purpose).Id;
        (await PutCategoryAsync(client, id, categoryId)).EnsureSuccessStatusCode();
    }
}
