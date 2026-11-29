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
        => await ReadCandidatesAsync(items, known, jobId, cancellationToken).ConfigureAwait(false) switch
        {
            Ok<ItemRows> candidates => await ReadAsync(items, known, jobId, candidates.Value, [itemId], cancellationToken).ConfigureAwait(false),
            Fail<StoreError> fail => fail
        };

    /// <summary>Reads the job's rename candidates with every row and baseline they depend on, so several reads can start from them without reading them again.</summary>
    /// <param name="items">The store of file rows.</param>
    /// <param name="known">The store of baselines.</param>
    /// <param name="jobId">The job whose candidates to read.</param>
    /// <param name="cancellationToken">Cancelling abandons the read and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>The candidates and their neighbours, empty when the job has none, or the <see cref="StoreError"/> of the first store read that failed. After a mass local delete this holds every deleted file.</returns>
    public static Task<Result<ItemRows, StoreError>> ReadCandidatesAsync(IItemStateStore items, IKnownSnapshotStore known, SyncJobId jobId, CancellationToken cancellationToken)
        => ThenAsync(items.ListRenameCandidatesAsync(jobId, cancellationToken), candidates => ExpandAsync(items, known, jobId, new Reach(candidates.ToDictionary(row => row.ItemId), []), [], cancellationToken));

    /// <summary>Reads the rows and baselines the states of several items depend on, starting from rename candidates already read by <see cref="ReadCandidatesAsync"/>.</summary>
    /// <param name="items">The store of file rows.</param>
    /// <param name="known">The store of baselines.</param>
    /// <param name="jobId">The job the items belong to.</param>
    /// <param name="candidates">The result of <see cref="ReadCandidatesAsync"/> for the same job; it is part of the result and is not read again.</param>
    /// <param name="itemIds">The items whose states are wanted. An item the job does not know adds nothing.</param>
    /// <param name="cancellationToken">Cancelling abandons the read and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>The candidates with the rows and baselines of the items, or the <see cref="StoreError"/> of the first store read that failed. Building from them gives each item the state the whole job gives it.</returns>
    public static Task<Result<ItemRows, StoreError>> ReadAsync(IItemStateStore items, IKnownSnapshotStore known, SyncJobId jobId, ItemRows candidates, IReadOnlyCollection<ItemId> itemIds, CancellationToken cancellationToken)
        => ExpandAsync(items, known, jobId, Reach.Closed(candidates), itemIds, cancellationToken);

    private static async Task<Result<ItemRows, StoreError>> ExpandAsync(IItemStateStore items, IKnownSnapshotStore known, SyncJobId jobId, Reach reach, IReadOnlyCollection<ItemId> itemIds, CancellationToken cancellationToken)
    {
        var rows = reach.Rows;
        var baselines = reach.Baselines;

        while (true)
        {
            var rowIds = baselines.Keys.Concat(itemIds).Where(id => !rows.ContainsKey(id) && reach.ReadRows.Add(id)).ToList();
            var baselineIds = rows.Keys.Concat(itemIds).Where(id => !baselines.ContainsKey(id) && reach.ReadBaselines.Add(id)).ToList();
            var paths = rows.Values.Select(row => row.Path).Concat(baselines.Values.Select(entry => entry.Snapshot.Path)).Where(reach.ReadPaths.Add).ToList();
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

    private static async Task<Result<ItemRows, StoreError>> ThenAsync(Task<Result<IReadOnlyList<StoredItem>, StoreError>> pending, Func<IReadOnlyList<StoredItem>, Task<Result<ItemRows, StoreError>>> next)
        => await pending.ConfigureAwait(false) switch
        {
            Ok<IReadOnlyList<StoredItem>> ok => await next(ok.Value).ConfigureAwait(false),
            Fail<StoreError> fail => fail
        };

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

    /// <summary>What an expansion has collected so far and which ids and paths it has already looked up.</summary>
    private sealed class Reach(Dictionary<ItemId, StoredItem> rows, Dictionary<ItemId, KnownEntry> baselines)
    {
        /// <summary>The rows found, by item.</summary>
        public Dictionary<ItemId, StoredItem> Rows { get; } = rows;

        /// <summary>The baselines found, by item.</summary>
        public Dictionary<ItemId, KnownEntry> Baselines { get; } = baselines;

        /// <summary>The items whose row was already looked up, found or not.</summary>
        public HashSet<ItemId> ReadRows { get; } = [];

        /// <summary>The items whose baseline was already looked up, found or not.</summary>
        public HashSet<ItemId> ReadBaselines { get; } = [];

        /// <summary>The paths whose rows and baselines were already read.</summary>
        public HashSet<RelativePath> ReadPaths { get; } = [];

        /// <summary>Starts from rows and baselines that already hold everything they depend on, so none of their ids or paths is read again.</summary>
        /// <param name="closed">A result of the expansion, such as the rename candidates.</param>
        /// <returns>A reach that only reads what new items add.</returns>
        public static Reach Closed(ItemRows closed)
        {
            var reach = new Reach(closed.Items.ToDictionary(row => row.ItemId), closed.Known.ToDictionary(entry => entry.ItemId));
            var ids = reach.Rows.Keys.Concat(reach.Baselines.Keys).ToList();
            reach.ReadRows.UnionWith(ids);
            reach.ReadBaselines.UnionWith(ids);
            reach.ReadPaths.UnionWith(reach.Rows.Values.Select(row => row.Path).Concat(reach.Baselines.Values.Select(entry => entry.Snapshot.Path)));

            return reach;
        }
    }
}
