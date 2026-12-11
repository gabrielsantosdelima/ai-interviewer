using System.Collections.Concurrent;

namespace Interviewer.Web.Sessions;

/// <summary>
/// One lock per session id for every operation that writes (parallel requests, two tabs, jobs), plus one for writes that
/// belong to no session (config, CV, workspace init, session creation). The host is the only writer of session state.
/// </summary>
public sealed class SessionLocks
{
    /// <summary>Not a valid session id, so it can never collide with one.</summary>
    public const string Workspace = "workspace";

    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new(StringComparer.Ordinal);

    public async Task<IDisposable> AcquireAsync(string key, CancellationToken cancellationToken = default)
    {
        var gate = _locks.GetOrAdd(key, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        return new Lease(gate);
    }

    private sealed class Lease(SemaphoreSlim gate) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                gate.Release();
            }
        }
    }
}
