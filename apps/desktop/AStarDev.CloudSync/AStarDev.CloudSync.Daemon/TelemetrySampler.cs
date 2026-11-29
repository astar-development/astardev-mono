using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Options;

namespace AStarDev.CloudSync.Daemon;

/// <summary>
/// Decides which routine log messages and spans are stored, keeping the first and then every <see cref="TelemetrySamplingOptions.StoreEvery"/>th of each kind.
/// Each source and event id pair counts on its own, so a rare message is still stored when a busy one is thinned out. Safe to call from any thread.
/// </summary>
internal sealed class TelemetrySampler(IOptions<TelemetrySamplingOptions> options)
{
    private readonly ConcurrentDictionary<(string Source, int EventId), StrongBox<long>> counts = new();
    private readonly long storeEvery = Math.Max(1, options.Value.StoreEvery);

    /// <summary>Counts one more entry of this kind and says whether it is one to store.</summary>
    /// <param name="source">The log category or span name.</param>
    /// <param name="eventId">The log event id; 0 for spans.</param>
    /// <returns><see langword="true"/> for the first entry of the kind and every <see cref="TelemetrySamplingOptions.StoreEvery"/>th after it.</returns>
    public bool ShouldStore(string source, int eventId) => (Interlocked.Increment(ref counts.GetOrAdd((source, eventId), static _ => new StrongBox<long>()).Value) - 1) % storeEvery == 0;
}
