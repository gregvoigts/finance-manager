namespace FinanceManager.Auth;

/// <summary>
/// Slows down guessing: the first attempts are free, then each one blocks all logins for twice as long as the last.
/// </summary>
/// <param name="time">The clock that measures the blocks. Tests replace it to move time forward.</param>
// shortcut: one counter for all clients, so a guesser also delays the owner by up to a minute; count per address if
// the app is ever reachable by strangers.
public class LoginThrottle(TimeProvider time)
{
    private const int FreeAttempts = 4;
    private const int MaxBlockSeconds = 60;

    private readonly Lock _lock = new();
    private int _attempts;
    private long _blockedSince;
    private TimeSpan _block;

    /// <summary>
    /// Returns how long to wait, or zero if the attempt may go ahead. An allowed attempt counts as failed until
    /// <see cref="Reset"/>, so parallel requests cannot slip in before the first failure is known.
    /// </summary>
    /// <returns>How long to wait, or zero if the attempt may go ahead.</returns>
    public TimeSpan BeginAttempt()
    {
        lock (_lock)
        {
            TimeSpan wait = _block - time.GetElapsedTime(_blockedSince);
            if (wait > TimeSpan.Zero)
            {
                return wait;
            }

            _attempts++;
            if (_attempts > FreeAttempts)
            {
                _blockedSince = time.GetTimestamp();
                _block = TimeSpan.FromSeconds(Math.Min(Math.Pow(2, _attempts - FreeAttempts - 1), MaxBlockSeconds));
            }

            return TimeSpan.Zero;
        }
    }

    /// <summary>Forgets the failed attempts and any block after a successful login.</summary>
    public void Reset()
    {
        lock (_lock)
        {
            _attempts = 0;
            _block = TimeSpan.Zero;
        }
    }
}
