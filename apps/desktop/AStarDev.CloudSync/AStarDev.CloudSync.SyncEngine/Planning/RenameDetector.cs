namespace AStarDev.CloudSync.SyncEngine;

/// <summary>Pairs deleted and created items of one side into renames. Pure: no I/O, no state. When a pairing is not proven or not unique it yields nothing, so the delete and the create stay as they are.</summary>
internal static class RenameDetector
{
    /// <summary>
    /// Finds local renames in two passes. First, equal filesystem identities pair items, but only when the size is also equal: a reused inode holding other content is not a rename.
    /// Then the items still unpaired are matched by fingerprint, size and modified time, but only when at least one identity is missing; two known, different identities never match.
    /// </summary>
    /// <param name="deleted">Known items that are gone locally.</param>
    /// <param name="created">Local items that match no known item.</param>
    /// <returns>Only the unique, proven pairs. A delete or create with several candidates, or none, is left out.</returns>
    public static IReadOnlyList<DetectedRename> DetectLocal(IReadOnlyList<DeletedItem> deleted, IReadOnlyList<RenameEvidence> created)
    {
        var sameIdentity = created.Where(target => target.Identity is not null).ToLookup(target => (target.Identity, target.Size));
        var byIdentity = Pair(deleted, known => sameIdentity[(known.Identity, known.Size)], IsIdentityMatch);
        var pairedItems = byIdentity.Select(rename => rename.ItemId).ToHashSet();
        var pairedPaths = byIdentity.Select(rename => rename.To).ToHashSet();
        var remainingDeleted = deleted.Where(item => !pairedItems.Contains(item.ItemId)).ToList();
        var remainingCreated = created.Where(target => target.Fingerprint is not null && !pairedPaths.Contains(target.Path)).ToList();
        var sameContent = remainingCreated.ToLookup(target => (target.Fingerprint, target.Size));
        var sameContentWithoutIdentity = remainingCreated.Where(target => target.Identity is null).ToLookup(target => (target.Fingerprint, target.Size));

        // shortcut: many files of one content and size with no identity are still compared pairwise; also bucket by modified time if that ever shows up in a profile.
        return [.. byIdentity, .. Pair(remainingDeleted, known => (known.Identity is null ? sameContent : sameContentWithoutIdentity)[(known.Fingerprint, known.Size)], IsFingerprintMatch)];
    }

    /// <summary>Finds remote renames. Only equal provider item ids pair items; content evidence is never used.</summary>
    /// <param name="deleted">Known items that are gone remotely, carrying their provider item id as identity.</param>
    /// <param name="created">Remote items that match no known item, carrying their provider item id as identity.</param>
    /// <returns>Only the unique, proven pairs. A delete or create with several candidates, or none, is left out.</returns>
    public static IReadOnlyList<DetectedRename> DetectRemote(IReadOnlyList<DeletedItem> deleted, IReadOnlyList<RenameEvidence> created)
    {
        var sameIdentity = created.Where(target => target.Identity is not null).ToLookup(target => target.Identity);

        return Pair(deleted, known => sameIdentity[known.Identity], IsRemoteMatch);
    }

    /// <summary>Pairs each delete with the creates its evidence can match; <paramref name="couldMatch"/> narrows the creates looked at and must leave out none that <paramref name="isMatch"/> accepts.</summary>
    private static IReadOnlyList<DetectedRename> Pair(IReadOnlyList<DeletedItem> deleted, Func<RenameEvidence, IEnumerable<RenameEvidence>> couldMatch, Func<RenameEvidence, RenameEvidence, bool> isMatch)
    {
        var candidates = deleted
            .SelectMany(item => couldMatch(item.Evidence).Where(target => target.Path != item.Evidence.Path && isMatch(item.Evidence, target)).Select(target => (Item: item, Target: target)))
            .ToList();
        var perItem = candidates.CountBy(pair => pair.Item).ToDictionary();
        var perTarget = candidates.CountBy(pair => pair.Target).ToDictionary();

        return [.. candidates
            .Where(pair => perItem[pair.Item] == 1 && perTarget[pair.Target] == 1)
            .Select(pair => new DetectedRename(pair.Item.ItemId, pair.Target.Path))];
    }

    private static bool IsRemoteMatch(RenameEvidence known, RenameEvidence current)
        => known.Identity is not null && known.Identity == current.Identity;

    private static bool IsIdentityMatch(RenameEvidence known, RenameEvidence current)
        => known.Identity is not null && known.Identity == current.Identity && known.Size == current.Size;

    private static bool IsFingerprintMatch(RenameEvidence known, RenameEvidence current)
        => (known.Identity is null || current.Identity is null)
            && known.Fingerprint is { } fingerprint
            && fingerprint == current.Fingerprint
            && known.Size == current.Size
            && ModifiedTimes.Same(known.ModifiedUtc, current.ModifiedUtc);
}
