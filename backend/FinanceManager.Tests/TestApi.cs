using System.Net.Http.Json;

namespace FinanceManager.Tests;

/// <summary>Requests that many tests need. All but the Post and Put ones fail if the app refuses them.</summary>
public static class TestApi
{
    /// <summary>Cancels the requests when the test is stopped.</summary>
    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    /// <summary>What the methods read of a category.</summary>
    /// <param name="Id">The category's id.</param>
    private record Category(int Id);

    /// <summary>What the methods read of a transaction.</summary>
    /// <param name="Id">The transaction's id.</param>
    /// <param name="Purpose">The purpose.</param>
    private record Entry(int Id, string Purpose);

    /// <summary>The transaction list.</summary>
    /// <param name="Transactions">The transactions of the first page.</param>
    private record EntryList(Entry[] Transactions);

    /// <summary>Asks to import a statement.</summary>
    /// <param name="client">The user's client.</param>
    /// <param name="file">The statement.</param>
    /// <param name="accountName">The name for a new account, or null if the account must exist.</param>
    /// <returns>The answer, which can be a refusal.</returns>
    public static async Task<HttpResponseMessage> PostStatementAsync(
        HttpClient client, byte[] file, string? accountName = null)
    {
        using var form = new MultipartFormDataContent { { new ByteArrayContent(file), "file", "umsaetze.csv" } };
        if (accountName is not null)
        {
            form.Add(new StringContent(accountName), "accountName");
        }

        return await client.PostAsync("/api/import", form, CancellationToken);
    }

    /// <summary>Imports a statement.</summary>
    /// <param name="client">The user's client.</param>
    /// <param name="file">The statement.</param>
    /// <param name="accountName">The name for a new account, or null if the account must exist.</param>
    /// <returns>A task that ends with the import.</returns>
    public static async Task ImportAsync(HttpClient client, byte[] file, string? accountName = null) =>
        (await PostStatementAsync(client, file, accountName)).EnsureSuccessStatusCode();

    /// <summary>Imports a statement and reads the summary.</summary>
    /// <typeparam name="T">Names the parts of the summary to read.</typeparam>
    /// <param name="client">The user's client.</param>
    /// <param name="file">The statement.</param>
    /// <param name="accountName">The name for a new account, or null if the account must exist.</param>
    /// <returns>The summary.</returns>
    public static async Task<T> ImportAsync<T>(HttpClient client, byte[] file, string? accountName = null)
    {
        HttpResponseMessage response = await PostStatementAsync(client, file, accountName);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>(CancellationToken))!;
    }

    /// <summary>Asks to create an account.</summary>
    /// <param name="client">The user's client.</param>
    /// <param name="name">The name.</param>
    /// <param name="iban">The IBAN as typed, or null for none.</param>
    /// <param name="balance">The balance in euros, or null if it is missing.</param>
    /// <param name="balanceDate">The day of the balance, as year, month and day, or null if it is missing.</param>
    /// <returns>The answer, which can be a refusal.</returns>
    public static Task<HttpResponseMessage> PostAccountAsync(
        HttpClient client, string? name, string? iban, decimal? balance, string? balanceDate) =>
        client.PostAsJsonAsync("/api/accounts", new { name, iban, balance, balanceDate }, CancellationToken);

    /// <summary>Creates an account.</summary>
    /// <param name="client">The user's client.</param>
    /// <param name="name">The name.</param>
    /// <param name="iban">The IBAN, or null for none.</param>
    /// <param name="balance">The balance in euros.</param>
    /// <param name="balanceDate">The day of the balance, as year, month and day.</param>
    /// <returns>A task that ends when the account exists.</returns>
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

    /// <summary>Asks to add a balance to an account.</summary>
    /// <param name="client">The user's client.</param>
    /// <param name="accountId">The number of the account.</param>
    /// <param name="balance">The balance in euros.</param>
    /// <param name="balanceDate">The day of the balance, as year, month and day.</param>
    /// <returns>The answer, which can be a refusal.</returns>
    public static Task<HttpResponseMessage> PostBalanceAsync(
        HttpClient client, int accountId, decimal balance, string balanceDate) =>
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

    /// <summary>Asks to assign a category to a transaction.</summary>
    /// <param name="client">The user's client.</param>
    /// <param name="transactionId">The transaction's id.</param>
    /// <param name="categoryId">The id of the category, or null for none.</param>
    /// <returns>The answer, which can be a refusal.</returns>
    public static Task<HttpResponseMessage> PutCategoryAsync(HttpClient client, int transactionId, int? categoryId) =>
        client.PutAsJsonAsync($"/api/transactions/{transactionId}/category", new { categoryId }, CancellationToken);

    /// <summary>Assigns a category as the user.</summary>
    /// <param name="client">The user's client.</param>
    /// <param name="purpose">
    /// The purpose of the transaction, which must be unique among the user's transactions.
    /// </param>
    /// <param name="categoryId">The id of the category, or null for none.</param>
    /// <returns>A task that ends when the category is saved.</returns>
    public static async Task CategorizeAsync(HttpClient client, string purpose, int? categoryId)
    {
        EntryList? list = await client.GetFromJsonAsync<EntryList>("/api/transactions", CancellationToken);
        int id = list!.Transactions.Single(entry => entry.Purpose == purpose).Id;
        (await PutCategoryAsync(client, id, categoryId)).EnsureSuccessStatusCode();
    }
}
