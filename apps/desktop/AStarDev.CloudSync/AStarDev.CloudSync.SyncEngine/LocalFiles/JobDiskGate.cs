using System.Collections.Concurrent;
using AStarDev.CloudSync.Domain;

namespace AStarDev.CloudSync.SyncEngine;

/// <summary>Keeps a job's local scans apart from the steps that rewrite and move its folder paths, so a scan never compares the paths of one side of a rename with the disk of the other.</summary>
internal sealed class JobDiskGate
{
    private readonly ConcurrentDictionary<SyncJobId, SemaphoreSlim> gates = new();

    /// <summary>Waits until nothing else holds the job; disposing the result lets the next one in. Not reentrant.</summary>
    public async Task<IDisposable> EnterAsync(SyncJobId syncJobId, CancellationToken cancellationToken)
    {
        var gate = gates.GetOrAdd(syncJobId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        return new Held(gate);
    }

    private sealed class Held(SemaphoreSlim gate) : IDisposable
    {
        public void Dispose() => gate.Release();
    }
}
