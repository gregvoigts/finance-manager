namespace FinanceManager.Tests;

/// <summary>
/// Shows the real time, but its timers count 20 milliseconds as a minute, so that tests do not wait for a time limit.
/// </summary>
public sealed class FastTimers : TimeProvider
{
    /// <inheritdoc/>
    /// <remarks>Shortens only <paramref name="dueTime"/>.</remarks>
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
        base.CreateTimer(callback, state, dueTime / 3000, period);
}
