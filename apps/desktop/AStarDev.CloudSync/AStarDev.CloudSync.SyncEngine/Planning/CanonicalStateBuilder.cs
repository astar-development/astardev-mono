using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.SyncEngine;

/// <summary>Turns stored item rows and baselines into one <see cref="CanonicalItemState"/> per logical item. Pure: no I/O, no state.</summary>
internal static class CanonicalStateBuilder
{
    /// <summary>
    /// Merges the rows into logical items. A local-only row joins the remote row at its path, or at the baseline path of a remotely renamed row, so one item never yields both an upload and a download.
    /// A baseline whose row was removed by a remote delete joins the local-only row at its path. A known item missing locally and a new local file that rename detection proves the same item become one renamed item; the missing item's last filesystem identity comes from the rows stored at its
    /// baseline path.
    /// </summary>
    /// <param name="items">Every stored file row of the job.</param>
    /// <param name="known">The baselines of the job.</param>
    /// <returns>One state per logical item. A joined item keeps the identity that carries a baseline, otherwise the identity of its remote row.</returns>
    public static IReadOnlyList<CanonicalItemState> Build(IReadOnlyList<StoredItem> items, IReadOnlyList<KnownEntry> known)
    {
        var baselines = known.ToDictionary(entry => entry.ItemId, entry => entry.Snapshot);
        var rowIds = items.Select(item => item.ItemId).ToHashSet();
        var anchored = items.Where(HasRemoteId).Select(item => new Logical(item.ItemId, item.Path, item.Local, item.Remote, item.LocalObserved)).ToList();
        var orphans = known.Where(entry => !rowIds.Contains(entry.ItemId)).Select(entry => new Logical(entry.ItemId, entry.Snapshot.Path, null, null, true)).ToList();
        var targets = new JoinTargets(anchored, orphans, baselines);
        var standalone = new List<Logical>();

        foreach (var localOnly in items.Where(item => !HasRemoteId(item) && (item.Local is not null || baselines.ContainsKey(item.ItemId))))
        {
            if (targets.Find(localOnly.Path) is Option<Logical>.Some target) targets.Join(target.Value, localOnly);
            else standalone.Add(new Logical(localOnly.ItemId, localOnly.Path, localOnly.Local, null, localOnly.LocalObserved));
        }

        var logical = anchored.Concat(orphans).Concat(standalone).ToList();
        ApplyLocalRenames(logical, standalone, baselines, items.Where(item => item.LastLocalIdentity is not null).GroupBy(item => item.Path).ToDictionary(group => group.Key, group => group.First().LastLocalIdentity!.Value));

        return [.. logical.Select(item => new CanonicalItemState(item.Id, baselines.GetValueOrDefault(item.Id), item.Local, item.Remote, item.LocalObserved))];
    }

    private static bool HasRemoteId(StoredItem item) => item.RemoteItemId.Value.Length > 0;

    private static void ApplyLocalRenames(List<Logical> logical, List<Logical> standalone, Dictionary<ItemId, KnownSnapshot> baselines, Dictionary<RelativePath, LocalIdentity> lastIdentities)
    {
        var deleted = logical
            .Where(item => item.Local is null && item.Remote is not null && baselines.ContainsKey(item.Id))
            .Select(item => new DeletedItem(item.Id, ToEvidence(baselines[item.Id], lastIdentities)))
            .ToList();
        var created = standalone
            .Where(item => item.Local is not null && item.Remote is null && !baselines.ContainsKey(item.Id))
            .ToList();
        var evidence = created.Select(item => ToEvidence(item.Local!)).ToList();

        var renames = RenameDetector.DetectLocal(deleted, evidence);
        if (renames.Count == 0) return;

        var byId = logical.DistinctBy(item => item.Id).ToDictionary(item => item.Id);
        var createdAt = created.DistinctBy(item => item.Local!.Path).ToDictionary(item => item.Local!.Path);
        var absorbed = new HashSet<Logical>();

        foreach (var rename in renames)
        {
            var moved = createdAt[rename.To];
            byId[rename.ItemId].Local = moved.Local;
            absorbed.Add(moved);
        }

        logical.RemoveAll(absorbed.Contains);
    }

    private static RenameEvidence ToEvidence(KnownSnapshot snapshot, Dictionary<RelativePath, LocalIdentity> lastIdentities)
        => new(snapshot.Path, snapshot.Size, snapshot.ModifiedUtc, snapshot.Fingerprint, lastIdentities.TryGetValue(snapshot.Path, out var identity) ? identity.Value : null);

    private static RenameEvidence ToEvidence(LocalSnapshot snapshot) => new(snapshot.Path, snapshot.Size, snapshot.ModifiedUtc, snapshot.Fingerprint, snapshot.Identity?.Value);

    /// <summary>Finds the item a local-only row joins, by path: first a remote row there, then a remote row whose baseline is there, then an orphaned baseline there. The earliest listed wins.</summary>
    private sealed class JoinTargets
    {
        private readonly Dictionary<ItemId, KnownSnapshot> baselines;
        private readonly Dictionary<RelativePath, Logical> anchoredAtPath;
        private readonly Dictionary<RelativePath, (int Position, Logical Item)> anchoredAtBaseline = [];
        private readonly Dictionary<RelativePath, Logical> orphanAtPath;
        private readonly Dictionary<Logical, int> positions;

        public JoinTargets(List<Logical> anchored, List<Logical> orphans, Dictionary<ItemId, KnownSnapshot> baselines)
        {
            this.baselines = baselines;
            anchoredAtPath = anchored.DistinctBy(item => item.Path).ToDictionary(item => item.Path);
            orphanAtPath = orphans.DistinctBy(item => item.Path).ToDictionary(item => item.Path);
            positions = anchored.Index().ToDictionary(entry => entry.Item, entry => entry.Index);
            foreach (var item in anchored) IndexBaseline(item);
        }

        public Option<Logical> Find(RelativePath path)
            => Option.FromNullable(anchoredAtPath.GetValueOrDefault(path)
                ?? (anchoredAtBaseline.TryGetValue(path, out var found) ? found.Item : null)
                ?? orphanAtPath.GetValueOrDefault(path));

        public void Join(Logical target, StoredItem localOnly)
        {
            target.Local = localOnly.Local ?? target.Local;
            target.LocalObserved |= localOnly.LocalObserved;
            if (!baselines.ContainsKey(localOnly.ItemId) || baselines.ContainsKey(target.Id)) return;

            target.Id = localOnly.ItemId;
            IndexBaseline(target);
        }

        // A remote row can gain a baseline by joining, so it must then be findable there, still ahead of the rows listed after it.
        private void IndexBaseline(Logical item)
        {
            if (!baselines.TryGetValue(item.Id, out var baseline) || !positions.TryGetValue(item, out var position)) return;
            if (!anchoredAtBaseline.TryGetValue(baseline.Path, out var held) || position < held.Position) anchoredAtBaseline[baseline.Path] = (position, item);
        }
    }

    private sealed class Logical(ItemId id, RelativePath path, LocalSnapshot? local, RemoteSnapshot? remote, bool localObserved)
    {
        public ItemId Id { get; set; } = id;

        public RelativePath Path { get; } = path;

        public LocalSnapshot? Local { get; set; } = local;

        public RemoteSnapshot? Remote { get; } = remote;

        public bool LocalObserved { get; set; } = localObserved;
    }
}
