using System.Collections.Immutable;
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
/// A single item reads the candidates only when rename detection could change its state: its own rows hold a file missing locally, or a new local file while the job has a file missing locally.
/// Nothing is cached, so every answer comes from reads made for that call.
/// </remarks>
internal static class ItemNeighbourhood
{
    /// <summary>Reads the rows and baselines the state of one item depends on.</summary>
    /// <param name="items">The store of file rows.</param>
    /// <param name="known">The store of baselines.</param>
    /// <param name="jobId">The job the item belongs to.</param>
    /// <param name="itemId">The item whose state is wanted. An item the job does not know yields nothing.</param>
    /// <param name="cancellationToken">Cancelling abandons the read and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>The rows and baselines, or the <see cref="StoreError"/> of the first store read that failed.</returns>
    public static Task<Result<ItemRows, StoreError>> ReadAsync(IItemStateStore items, IKnownSnapshotStore known, SyncJobId jobId, ItemId itemId, CancellationToken cancellationToken)
        => ReadOwnAsync(items, known, jobId, [itemId], cancellationToken);

    /// <summary>Reads the rows and baselines the states of a few items depend on, with the job's rename candidates only when rename detection could change one of those states.</summary>
    /// <param name="items">The store of file rows.</param>
    /// <param name="known">The store of baselines.</param>
    /// <param name="jobId">The job the items belong to.</param>
    /// <param name="itemIds">The items whose states are wanted. An item the job does not know adds nothing.</param>
    /// <param name="cancellationToken">Cancelling abandons the read and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>The rows and baselines, or the <see cref="StoreError"/> of the first store read that failed.</returns>
    public static Task<Result<ItemRows, StoreError>> ReadOwnAsync(IItemStateStore items, IKnownSnapshotStore known, SyncJobId jobId, IReadOnlyCollection<ItemId> itemIds, CancellationToken cancellationToken)
        => ReadAsync(items, known, jobId, new ItemRows([], []), itemIds, cancellationToken)
            .BindAsync(own => NeedsCandidatesAsync(items, jobId, own, cancellationToken)
                .BindAsync(needed => needed
                    ? ReadCandidatesAsync(items, known, jobId, cancellationToken).BindAsync(candidates => ReadAsync(items, known, jobId, candidates, itemIds, cancellationToken))
                    : Task.FromResult<Result<ItemRows, StoreError>>(new Ok<ItemRows, StoreError>(own))));

    // Rename detection pairs a file missing locally with a new local file, so rows holding neither keep their state whatever the rest of the job holds.
    private static Task<Result<bool, StoreError>> NeedsCandidatesAsync(IItemStateStore items, SyncJobId jobId, ItemRows own, CancellationToken cancellationToken)
    {
        var baselined = own.Known.Select(entry => entry.ItemId).ToHashSet();
        if (own.Items.Any(row => row.Local is null && baselined.Contains(row.ItemId))) return Task.FromResult<Result<bool, StoreError>>(new Ok<bool, StoreError>(true));
        if (!own.Items.Any(row => row.Local is not null && row.RemoteItemId.Value.Length == 0 && !baselined.Contains(row.ItemId))) return Task.FromResult<Result<bool, StoreError>>(new Ok<bool, StoreError>(false));

        return items.HasLocallyMissingAsync(jobId, cancellationToken);
    }

    /// <summary>Reads the job's rename candidates with every row and baseline they depend on, so several reads can start from them without reading them again.</summary>
    /// <param name="items">The store of file rows.</param>
    /// <param name="known">The store of baselines.</param>
    /// <param name="jobId">The job whose candidates to read.</param>
    /// <param name="cancellationToken">Cancelling abandons the read and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>The candidates and their neighbours, empty when the job has none, or the <see cref="StoreError"/> of the first store read that failed. After a mass local delete this holds every deleted file.</returns>
    public static Task<Result<ItemRows, StoreError>> ReadCandidatesAsync(IItemStateStore items, IKnownSnapshotStore known, SyncJobId jobId, CancellationToken cancellationToken)
        => items.ListRenameCandidatesAsync(jobId, cancellationToken).BindAsync(candidates => ExpandAsync(items, known, jobId, Reach.Open(candidates), [], cancellationToken));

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

    /// <summary>Indexes rename candidates and builds their states once, so a plan of many pages does that work once.</summary>
    /// <param name="candidates">The result of <see cref="ReadCandidatesAsync"/>.</param>
    /// <returns>The candidates, ready to answer pages.</returns>
    public static IndexedCandidates Index(ItemRows candidates) => new(candidates);

    private static Task<Result<ItemRows, StoreError>> ExpandAsync(IItemStateStore items, IKnownSnapshotStore known, SyncJobId jobId, Reach reach, IReadOnlyCollection<ItemId> itemIds, CancellationToken cancellationToken)
    {
        var rowIds = reach.BaselineIds.Concat(itemIds).Where(id => !reach.RowIds.Contains(id) && !reach.ReadRows.Contains(id)).Distinct().ToList();
        var baselineIds = reach.RowIds.Concat(itemIds).Where(id => !reach.BaselineIds.Contains(id) && !reach.ReadBaselines.Contains(id)).Distinct().ToList();
        var paths = reach.Rows.Select(row => row.Path).Concat(reach.Baselines.Select(entry => entry.Snapshot.Path)).Where(path => !reach.ReadPaths.Contains(path)).Distinct().ToList();
        if (rowIds.Count == 0 && baselineIds.Count == 0 && paths.Count == 0) return Task.FromResult<Result<ItemRows, StoreError>>(new Ok<ItemRows, StoreError>(new ItemRows(reach.Rows, reach.Baselines)));

        var asked = reach with { ReadRows = reach.ReadRows.Union(rowIds), ReadBaselines = reach.ReadBaselines.Union(baselineIds), ReadPaths = reach.ReadPaths.Union(paths) };

        return ReadEachAsync([() => ReadIfAnyAsync(rowIds, ids => items.ListAsync(jobId, ids, cancellationToken)), () => ReadIfAnyAsync(paths, atPaths => items.ListAtPathsAsync(jobId, atPaths, cancellationToken))])
            .BindAsync(async Task<Result<Reach, StoreError>> (found) => (await ReadEachAsync([() => ReadIfAnyAsync(baselineIds, ids => known.ListAsync(jobId, ids, cancellationToken)), () => ReadIfAnyAsync(paths, atPaths => known.ListAtPathsAsync(jobId, atPaths, cancellationToken))])
                .ConfigureAwait(false)).Map(foundBaselines => asked.With(found, foundBaselines)))
            .BindAsync(grown => ExpandAsync(items, known, jobId, grown, itemIds, cancellationToken));
    }

    private static Task<Result<IReadOnlyList<T>, StoreError>> ReadIfAnyAsync<TKey, T>(IReadOnlyCollection<TKey> keys, Func<IReadOnlyCollection<TKey>, Task<Result<IReadOnlyList<T>, StoreError>>> read)
        => keys.Count == 0 ? Task.FromResult<Result<IReadOnlyList<T>, StoreError>>(new Ok<IReadOnlyList<T>, StoreError>([])) : read(keys);

    private static async Task<Result<IReadOnlyList<T>, StoreError>> ReadEachAsync<T>(IReadOnlyList<Func<Task<Result<IReadOnlyList<T>, StoreError>>>> reads)
    {
        var all = await reads.FoldAsync(ImmutableList<T>.Empty, async (found, read) => (await read().ConfigureAwait(false)).Map(outcome => found.AddRange(outcome))).ConfigureAwait(false);

        return all.Map(found => (IReadOnlyList<T>)found);
    }

    /// <summary>The rename candidates of one plan, indexed and built once. A page then reads and builds only the rows the candidates do not already hold.</summary>
    public sealed class IndexedCandidates
    {
        private readonly ItemRows candidates;
        private readonly Reach unread;
        private readonly ImmutableHashSet<ItemId> ids;
        private readonly ILookup<ItemId, CanonicalItemState> states;

        internal IndexedCandidates(ItemRows candidates)
        {
            this.candidates = candidates;
            var closed = Reach.Closed(candidates);
            ids = closed.ReadRows;
            unread = Reach.Open([]) with { ReadRows = ids, ReadBaselines = ids, ReadPaths = closed.ReadPaths };
            states = CanonicalStateBuilder.Build(candidates.Items, candidates.Known).ToLookup(state => state.ItemId);
        }

        /// <summary>Reads and builds the states of one page of items.</summary>
        /// <param name="items">The store of file rows.</param>
        /// <param name="known">The store of baselines.</param>
        /// <param name="jobId">The job the candidates were read from.</param>
        /// <param name="page">The items whose states are wanted. An item the job does not know, or one merged into another, yields nothing.</param>
        /// <param name="cancellationToken">Cancelling abandons the read and surfaces as <see cref="OperationCanceledException"/>.</param>
        /// <returns>The states the candidates and the page's rows give those items, or the <see cref="StoreError"/> of the first store read that failed.</returns>
        public async Task<Result<IReadOnlyList<CanonicalItemState>, StoreError>> StatesAsync(IItemStateStore items, IKnownSnapshotStore known, SyncJobId jobId, IReadOnlyCollection<ItemId> page, CancellationToken cancellationToken)
            => (await ExpandAsync(items, known, jobId, unread, page, cancellationToken).ConfigureAwait(false)).Map(found => StatesOf(found, page));

        private IReadOnlyList<CanonicalItemState> StatesOf(ItemRows found, IReadOnlyCollection<ItemId> page)
        {
            var added = new ItemRows([.. found.Items.Where(row => !ids.Contains(row.ItemId))], [.. found.Known.Where(entry => !ids.Contains(entry.ItemId))]);
            var wanted = page.ToHashSet();
            // Rows written since the candidates were read can join or pair with them; only then is everything built together again.
            if (TouchesCandidates(added)) return [.. CanonicalStateBuilder.Build([.. candidates.Items, .. added.Items], [.. candidates.Known, .. added.Known]).Where(state => wanted.Contains(state.ItemId))];

            return [.. page.SelectMany(id => states[id]), .. CanonicalStateBuilder.Build(added.Items, added.Known).Where(state => wanted.Contains(state.ItemId))];
        }

        private bool TouchesCandidates(ItemRows added)
        {
            var baselined = added.Known.Select(entry => entry.ItemId).ToHashSet();

            return added.Items.Any(row => unread.ReadPaths.Contains(row.Path) || IsRenameCandidate(row, baselined.Contains(row.ItemId)))
                || added.Known.Any(entry => unread.ReadPaths.Contains(entry.Snapshot.Path));
        }

        private static bool IsRenameCandidate(StoredItem row, bool baselined)
            => baselined ? row.Local is null : row.Local is not null && row.RemoteItemId.Value.Length == 0;
    }

    /// <summary>What an expansion has collected so far, in the order found, and which ids and paths it has already looked up. Each round makes a new one.</summary>
    /// <param name="Rows">The rows found, first found first.</param>
    /// <param name="RowIds">The items of <paramref name="Rows"/>.</param>
    /// <param name="Baselines">The baselines found, first found first.</param>
    /// <param name="BaselineIds">The items of <paramref name="Baselines"/>.</param>
    /// <param name="ReadRows">The items whose row was already looked up, found or not.</param>
    /// <param name="ReadBaselines">The items whose baseline was already looked up, found or not.</param>
    /// <param name="ReadPaths">The paths whose rows and baselines were already read.</param>
    private sealed record Reach(ImmutableList<StoredItem> Rows, ImmutableHashSet<ItemId> RowIds, ImmutableList<KnownEntry> Baselines, ImmutableHashSet<ItemId> BaselineIds, ImmutableHashSet<ItemId> ReadRows, ImmutableHashSet<ItemId> ReadBaselines, ImmutableHashSet<RelativePath> ReadPaths)
    {
        /// <summary>Starts from rows whose ids and paths still have to be looked up, such as the rename candidates as listed.</summary>
        /// <param name="rows">The rows to start from.</param>
        /// <returns>A reach holding the rows that has read nothing yet.</returns>
        public static Reach Open(IReadOnlyList<StoredItem> rows)
            => new Reach(ImmutableList<StoredItem>.Empty, [], ImmutableList<KnownEntry>.Empty, [], [], [], []).With(rows, []);

        /// <summary>Starts from rows and baselines that already hold everything they depend on, so none of their ids or paths is read again.</summary>
        /// <param name="closed">A result of the expansion, such as the rename candidates.</param>
        /// <returns>A reach that only reads what new items add.</returns>
        public static Reach Closed(ItemRows closed)
        {
            var open = Open(closed.Items).With([], closed.Known);
            var ids = open.RowIds.Union(open.BaselineIds);

            return open with { ReadRows = ids, ReadBaselines = ids, ReadPaths = [.. open.Rows.Select(row => row.Path).Concat(open.Baselines.Select(entry => entry.Snapshot.Path))] };
        }

        /// <summary>Adds the rows and baselines not held yet; the first one found for an item wins.</summary>
        /// <param name="rows">Rows just read.</param>
        /// <param name="baselines">Baselines just read.</param>
        /// <returns>A new reach; this one is unchanged.</returns>
        public Reach With(IReadOnlyList<StoredItem> rows, IReadOnlyList<KnownEntry> baselines)
        {
            var newRows = rows.Where(row => !RowIds.Contains(row.ItemId)).DistinctBy(row => row.ItemId).ToList();
            var newBaselines = baselines.Where(entry => !BaselineIds.Contains(entry.ItemId)).DistinctBy(entry => entry.ItemId).ToList();

            return this with { Rows = Rows.AddRange(newRows), RowIds = RowIds.Union(newRows.Select(row => row.ItemId)), Baselines = Baselines.AddRange(newBaselines), BaselineIds = BaselineIds.Union(newBaselines.Select(entry => entry.ItemId)) };
        }
    }
}
