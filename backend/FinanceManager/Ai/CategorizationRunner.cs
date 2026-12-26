using FinanceManager.Data;
using Microsoft.EntityFrameworkCore;

namespace FinanceManager.Ai;

/// <summary>
/// Lets the AI categorize uncategorized transactions in the background, with at most one run per user. The state is
/// only in memory: a restart ends a run, and the next one continues with what is still uncategorized.
/// </summary>
public sealed class CategorizationRunner(IServiceScopeFactory scopes, ILogger<CategorizationRunner> logger) : IHostedService
{
    private sealed class Run
    {
        public bool Active { get; set; }

        /// <summary>Started again while active, so transactions may have been added or become uncategorized.</summary>
        public bool Repeat { get; set; }

        /// <summary>Why the last run failed, in German. Null after a successful one.</summary>
        public string? Error { get; set; }

        public Task Task { get; set; } = Task.CompletedTask;
    }

    private readonly CancellationTokenSource _stopping = new();

    /// <summary>By user id. Also the lock for its values.</summary>
    private readonly Dictionary<int, Run> _runs = [];

    /// <summary>Returns immediately. An active run is repeated once for what is then uncategorized.</summary>
    public void Start(int userId)
    {
        lock (_runs)
        {
            if (!_runs.TryGetValue(userId, out var run))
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

    public (bool Active, string? Error) GetStatus(int userId)
    {
        lock (_runs)
        {
            return _runs.TryGetValue(userId, out var run) ? (run.Active, run.Error) : (false, null);
        }
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken)
    {
        lock (_runs)
        {
            _stopping.Cancel();
            return Task.WhenAll(_runs.Values.Select(run => run.Task)).WaitAsync(cancellationToken);
        }
    }

    /// <summary>Never throws, because nobody would notice.</summary>
    private async Task RunAsync(int userId, Run run)
    {
        string? error = null;
        try
        {
            // Each repeat uses up a trigger and starts at the first transaction, because older ones may have become
            // uncategorized meanwhile. Within a pass the ids only grow, so it ends even if the AI finds no category.
            do
            {
                var lastId = 0;
                while (await CategorizeNextAsync(userId, lastId, _stopping.Token) is { } id)
                {
                    lastId = id;
                }
            }
            while (TakeRepeat());
        }
        catch (OperationCanceledException) when (_stopping.IsCancellationRequested)
        {
        }
        // shortcut: a transaction the endpoint always fails on blocks the later ones; skip it if that ever happens.
        catch (AiException e)
        {
            error = e.Message;
        }
        catch (Exception e)
        {
            logger.LogError(e, "The AI categorization failed.");
            error = "Die KI-Zuordnung ist wegen eines unerwarteten Fehlers abgebrochen. Das Protokoll der App nennt den Grund.";
        }

        lock (_runs)
        {
            // After a success, TakeRepeat has already ended the run, and a new one may be active.
            if (error is not null || _stopping.IsCancellationRequested)
            {
                run.Active = false;
                run.Error = error;
            }
        }

        // Ends the run in the same step as the check, so that no start gets lost in between.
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
                return false;
            }
        }
    }

    /// <summary>
    /// Asks the AI about the first uncategorized transaction after the given one. Returns its id, or null if there is
    /// none or nothing to choose from.
    /// </summary>
    private async Task<int?> CategorizeNextAsync(int userId, int lastId, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        // Read again for each transaction, because the user may change them during a run.
        var settings = await db.AiSettings.AsNoTracking().SingleOrDefaultAsync(s => s.UserId == userId, cancellationToken);
        var categories = await db.Categories.AsNoTracking()
            .Where(category => category.UserId == userId)
            .OrderBy(category => category.Id)
            .ToListAsync(cancellationToken);
        if (settings is null || categories.Count == 0)
        {
            return null;
        }

        var transaction = await db.MovementSides.AsNoTracking()
            .Where(side => side.Account.UserId == userId
                && side.MovementId > lastId
                && side.Movement.CategoryId == null
                && side.Movement.Sides.Count == 1)
            .OrderBy(side => side.MovementId)
            .FirstOrDefaultAsync(cancellationToken);
        if (transaction is null)
        {
            return null;
        }

        var examples = await CategorizationPrompt.FindExamplesAsync(db, userId, transaction.Counterparty, cancellationToken);
        var client = scope.ServiceProvider.GetRequiredService<ChatCompletionsClient>();
        var answer = await client.CompleteAsync(
            settings, CategorizationPrompt.Create(transaction, categories, examples), cancellationToken);
        if (CategorizationPrompt.ParseAnswer(answer, categories) is var (categoryId, confidence))
        {
            await SaveAsync(db, userId, transaction.MovementId, categoryId, confidence, cancellationToken);
        }

        return transaction.MovementId;
    }

    /// <summary>Saves the answer unless the user has changed the transaction or deleted the category in the meantime.</summary>
    private static async Task SaveAsync(
        AppDbContext db, int userId, int movementId, int categoryId, int confidence, CancellationToken cancellationToken)
    {
        // Without the lock, the update could miss a conversion into a transfer that is not committed yet.
        await using var exclusive = await db.BeginExclusiveAsync(userId, cancellationToken);
        await db.Movements
            .Where(movement => movement.Id == movementId
                && movement.CategoryId == null
                && movement.Sides.Count == 1
                && db.Categories.Any(category => category.Id == categoryId && category.UserId == userId))
            .ExecuteUpdateAsync(
                movement => movement
                    .SetProperty(m => m.CategoryId, categoryId)
                    .SetProperty(m => m.CategorizedBy, Categorizer.Ai)
                    .SetProperty(m => m.Confidence, confidence),
                cancellationToken);
        await exclusive.CommitAsync(cancellationToken);
    }
}
