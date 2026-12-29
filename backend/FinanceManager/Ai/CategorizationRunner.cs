using FinanceManager.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace FinanceManager.Ai;

/// <summary>
/// Lets the AI categorize uncategorized transactions in the background, with at most one run per user. The state is
/// only in memory: a restart ends a run, and the next one continues with what is still uncategorized.
/// </summary>
/// <param name="scopes">Creates the services for each request to the AI.</param>
/// <param name="logger">Receives unexpected errors.</param>
public sealed class CategorizationRunner(IServiceScopeFactory scopes, ILogger<CategorizationRunner> logger)
    : IHostedService
{
    /// <summary>The state of the categorization for one user.</summary>
    private sealed class Run
    {
        /// <summary>Whether the background task is working, or about to start.</summary>
        public bool Active { get; set; }

        /// <summary>Started again while active, so transactions may have been added or become uncategorized.</summary>
        public bool Repeat { get; set; }

        /// <summary>Why the last run failed, in German. Null after a successful one.</summary>
        public string? Error { get; set; }

        /// <summary>What to change, in German, if the last run got unreadable answers. Otherwise null.</summary>
        public string? Hint { get; set; }

        /// <summary>The background task of the last run, which never fails.</summary>
        public Task Task { get; set; } = Task.CompletedTask;
    }

    /// <summary>Canceled when the app shuts down.</summary>
    private readonly CancellationTokenSource _stopping = new();

    /// <summary>By user id. Also the lock for its values.</summary>
    private readonly Dictionary<int, Run> _runs = [];

    /// <summary>Returns immediately. An active run is repeated once for what is then uncategorized.</summary>
    /// <param name="userId">The user whose transactions to categorize.</param>
    public void Start(int userId)
    {
        lock (_runs)
        {
            if (!_runs.TryGetValue(userId, out Run? run))
            {
                _runs[userId] = run = new Run();
            }

            if (run.Active)
            {
                run.Repeat = true;
            }
            else if (!_stopping.IsCancellationRequested)
            {
                run.Active = true;
                run.Repeat = false;
                run.Task = Task.Run(() => RunAsync(userId, run));
            }
        }
    }

    /// <summary>Returns the state of the categorization.</summary>
    /// <param name="userId">The user whose state to return.</param>
    /// <returns>
    /// Whether a run is active, why the last finished one failed, and what to change if it got unreadable answers. The
    /// texts are in German, or null if there is nothing to report.
    /// </returns>
    public (bool Active, string? Error, string? Hint) GetStatus(int userId)
    {
        lock (_runs)
        {
            return _runs.TryGetValue(userId, out Run? run) ? (run.Active, run.Error, run.Hint) : (false, null, null);
        }
    }

    /// <inheritdoc/>
    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc/>
    /// <remarks>Cancels all runs and waits for their end.</remarks>
    public Task StopAsync(CancellationToken cancellationToken)
    {
        lock (_runs)
        {
            _stopping.Cancel();
            return Task.WhenAll(_runs.Values.Select(run => run.Task)).WaitAsync(cancellationToken);
        }
    }

    /// <summary>Categorizes until nothing is left to ask. Never throws, because nobody would notice.</summary>
    /// <param name="userId">The user whose transactions to categorize.</param>
    /// <param name="run">The state to update at the end.</param>
    /// <returns>A task that ends with the run.</returns>
    private async Task RunAsync(int userId, Run run)
    {
        string? error = null;
        string? hint = null;
        try
        {
            // Each repeat uses up a trigger and starts at the first transaction, because older ones may have become
            // uncategorized meanwhile. Within a pass the ids only grow, so it ends even if the AI finds no category.
            do
            {
                var lastId = 0;
                while (await CategorizeNextAsync(userId, lastId, _stopping.Token) is { } result)
                {
                    lastId = result.LastId;
                    hint = result.Hint ?? hint;
                }
            }
            while (TakeRepeat());
        }
        catch (OperationCanceledException) when (_stopping.IsCancellationRequested)
        {
        }
        // shortcut: a request the endpoint always fails on blocks the later ones; skip it if that ever happens.
        catch (AiException exception)
        {
            error = exception.Message;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "The AI categorization failed.");
            error = "Die KI-Zuordnung ist wegen eines unerwarteten Fehlers abgebrochen. "
                + "Das Protokoll der App nennt den Grund.";
        }

        lock (_runs)
        {
            // After a success, TakeRepeat has already ended the run, and a new one may be active.
            if (error is not null || _stopping.IsCancellationRequested)
            {
                run.Active = false;
                run.Error = error;
                run.Hint = hint;
            }
        }

        // Returns whether to repeat the run. If not, ends it in the same step, so that no start gets lost in between.
        bool TakeRepeat()
        {
            lock (_runs)
            {
                if (run.Repeat)
                {
                    run.Repeat = false;
                    return true;
                }

                run.Active = false;
                run.Error = null;
                run.Hint = hint;
                return false;
            }
        }
    }

    /// <summary>
    /// Asks the AI about the next uncategorized transactions, as many as the settings allow in one request, and saves
    /// the usable part of the answer.
    /// </summary>
    /// <param name="userId">The user whose transactions to categorize.</param>
    /// <param name="lastId">The last id of the previous request, 0 to start with the first transaction.</param>
    /// <param name="cancellationToken">Cancels the request to the AI.</param>
    /// <returns>
    /// The last id of this request, and what to change if the answer was unreadable. Null if there is no transaction
    /// left or nothing to choose from.
    /// </returns>
    /// <exception cref="AiException">The AI service gave no usable response.</exception>
    private async Task<(int LastId, string? Hint)?> CategorizeNextAsync(
        int userId, int lastId, CancellationToken cancellationToken)
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        // Read again for each request, because the user may change them during a run.
        AiSettings? settings = await db.AiSettings.AsNoTracking()
            .SingleOrDefaultAsync(settings => settings.UserId == userId, cancellationToken);
        List<Category> categories = await db.Categories.AsNoTracking()
            .Where(category => category.UserId == userId)
            .OrderBy(category => category.Id)
            .ToListAsync(cancellationToken);
        if (settings is null || categories.Count == 0)
        {
            return null;
        }

        List<MovementSide> transactions = await db.MovementSides.AsNoTracking()
            .Where(side => side.Account.UserId == userId
                && side.MovementId > lastId
                && side.Movement.CategoryId == null
                && side.Movement.Sides.Count == 1)
            .OrderBy(side => side.MovementId)
            .Take(settings.TransactionsPerRequest)
            .ToListAsync(cancellationToken);
        if (transactions.Count == 0)
        {
            return null;
        }

        var examples = new List<CategorizationPrompt.Example>();
        foreach (string counterparty in transactions.Select(transaction => transaction.Counterparty).Distinct())
        {
            examples.AddRange(await CategorizationPrompt.FindExamplesAsync(
                db, userId, counterparty, settings.ExamplesPerTransaction, cancellationToken));
        }

        ChatCompletionsClient client = scope.ServiceProvider.GetRequiredService<ChatCompletionsClient>();
        string? answer = await client.CompleteAsync(
            settings, CategorizationPrompt.Create(transactions, categories, examples.Distinct()), cancellationToken);
        int newLastId = transactions[^1].MovementId;
        if (answer is null || CategorizationPrompt.ParseAnswer(answer, categories) is not { } entries)
        {
            return (newLastId, settings.TransactionsPerRequest > 1
                ? "Stelle in den KI-Einstellungen weniger Umsätze pro Anfrage ein und starte die Zuordnung erneut."
                : "Trage in den KI-Einstellungen ein anderes Modell ein und starte die Zuordnung erneut.");
        }

        foreach (CategorizationPrompt.Categorization entry in entries)
        {
            if (entry.Number >= 1 && entry.Number <= transactions.Count)
            {
                await SaveAsync(
                    db,
                    userId,
                    transactions[entry.Number - 1].MovementId,
                    entry.CategoryId,
                    entry.Confidence,
                    cancellationToken);
            }
        }

        return (newLastId, null);
    }

    /// <summary>
    /// Saves a categorization unless the user has changed the transaction or deleted the category in the meantime.
    /// </summary>
    /// <param name="db">The database.</param>
    /// <param name="userId">The user who owns the transaction.</param>
    /// <param name="movementId">The transaction.</param>
    /// <param name="categoryId">The category the AI chose.</param>
    /// <param name="confidence">In percent.</param>
    /// <param name="cancellationToken">Cancels the change.</param>
    /// <returns>A task that ends when the change is committed.</returns>
    private static async Task SaveAsync(
        AppDbContext db,
        int userId,
        int movementId,
        int categoryId,
        int confidence,
        CancellationToken cancellationToken)
    {
        // Without the lock, the update could miss a conversion into a transfer that is not committed yet.
        await using IDbContextTransaction exclusive = await db.BeginExclusiveAsync(userId, cancellationToken);
        await db.Movements
            .Where(movement => movement.Id == movementId
                && movement.CategoryId == null
                && movement.Sides.Count == 1
                && db.Categories.Any(category => category.Id == categoryId && category.UserId == userId))
            .ExecuteUpdateAsync(
                update => update
                    .SetProperty(movement => movement.CategoryId, categoryId)
                    .SetProperty(movement => movement.CategorizedBy, Categorizer.Ai)
                    .SetProperty(movement => movement.Confidence, confidence),
                cancellationToken);
        await exclusive.CommitAsync(cancellationToken);
    }
}
