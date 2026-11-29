using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.SyncEngine;

/// <summary>
/// Reads only the rows and baselines that can change the canonical state of one item, so carrying out an operation does not read the whole job.
/// Building from them gives the item the same state <see cref="CanonicalStateBuilder"/> gives it from the whole job.
/// </summary>
/// <remarks>
/// Rows affect each other only through paths: a local-only row joins a row at its path or at that row's baseline path, an orphaned baseline joins the row at its path,
/// and the last identity of a missing item is read at its baseline path. Local rename detection pairs across the whole job, so every rename candidate is read too.
/// From the item and the candidates, the rows and baselines at every path and id found are added until nothing new appears.
/// </remarks>
internal static class ItemNeighbourhood
{
    /// <summary>Reads the rows and baselines the state of one item depends on.</summary>
    /// <param name="items">The store of file rows.</param>
    /// <param name="known">The store of baselines.</param>
    /// <param name="jobId">The job the item belongs to.</param>
    /// <param name="itemId">The item whose state is wanted. An item the job does not know yields only the rename candidates.</param>
    /// <param name="cancellationToken">Cancelling abandons the read and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>The rows and baselines, or the <see cref="StoreError"/> of the first store read that failed.</returns>
    public static async Task<Result<ItemRows, StoreError>> ReadAsync(IItemStateStore items, IKnownSnapshotStore known, SyncJobId jobId, ItemId itemId, CancellationToken cancellationToken)
    {
        var candidates = await items.ListRenameCandidatesAsync(jobId, cancellationToken).ConfigureAwait(false);
        if (candidates.Value is Fail<StoreError> candidatesFailure) return candidatesFailure;

        var rows = ((Ok<IReadOnlyList<StoredItem>>)candidates.Value).Value.ToDictionary(row => row.ItemId);
        var baselines = new Dictionary<ItemId, KnownEntry>();
        var readRows = new HashSet<ItemId>();
        var readBaselines = new HashSet<ItemId>();
        var readPaths = new HashSet<RelativePath>();

        while (true)
        {
            var rowIds = baselines.Keys.Append(itemId).Where(id => !rows.ContainsKey(id) && readRows.Add(id)).ToList();
            var baselineIds = rows.Keys.Append(itemId).Where(id => !baselines.ContainsKey(id) && readBaselines.Add(id)).ToList();
            var paths = rows.Values.Select(row => row.Path).Concat(baselines.Values.Select(entry => entry.Snapshot.Path)).Where(readPaths.Add).ToList();
            if (rowIds.Count == 0 && baselineIds.Count == 0 && paths.Count == 0) return new Ok<ItemRows>(new ItemRows([.. rows.Values], [.. baselines.Values]));

            var found = await ReadEachAsync([() => ReadIfAnyAsync(rowIds, ids => items.ListAsync(jobId, ids, cancellationToken)), () => ReadIfAnyAsync(paths, atPaths => items.ListAtPathsAsync(jobId, atPaths, cancellationToken))]).ConfigureAwait(false);
            if (found.Value is Fail<StoreError> rowsFailure) return rowsFailure;

            var foundBaselines = await ReadEachAsync([() => ReadIfAnyAsync(baselineIds, ids => known.ListAsync(jobId, ids, cancellationToken)), () => ReadIfAnyAsync(paths, atPaths => known.ListAtPathsAsync(jobId, atPaths, cancellationToken))]).ConfigureAwait(false);
            if (foundBaselines.Value is Fail<StoreError> baselinesFailure) return baselinesFailure;

            foreach (var row in ((Ok<IReadOnlyList<StoredItem>>)found.Value).Value)
                rows.TryAdd(row.ItemId, row);
            foreach (var entry in ((Ok<IReadOnlyList<KnownEntry>>)foundBaselines.Value).Value)
                baselines.TryAdd(entry.ItemId, entry);
        }
    }

    private static Task<Result<IReadOnlyList<T>, StoreError>> ReadIfAnyAsync<TKey, T>(IReadOnlyCollection<TKey> keys, Func<IReadOnlyCollection<TKey>, Task<Result<IReadOnlyList<T>, StoreError>>> read)
        => keys.Count == 0 ? Task.FromResult<Result<IReadOnlyList<T>, StoreError>>(new Ok<IReadOnlyList<T>>([])) : read(keys);

    private static async Task<Result<IReadOnlyList<T>, StoreError>> ReadEachAsync<T>(IReadOnlyList<Func<Task<Result<IReadOnlyList<T>, StoreError>>>> reads)
    {
        var all = new List<T>();
        foreach (var read in reads)
        {
            var outcome = await read().ConfigureAwait(false);
            if (outcome.Value is Fail<StoreError> failure) return failure;

            all.AddRange(((Ok<IReadOnlyList<T>>)outcome.Value).Value);
        }

        return new Ok<IReadOnlyList<T>>(all);
    }
}
