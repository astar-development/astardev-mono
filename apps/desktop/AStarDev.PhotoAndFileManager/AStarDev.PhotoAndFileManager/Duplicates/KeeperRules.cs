using AStarDev.PhotoAndFileManager.PhotoIndex;

namespace AStarDev.PhotoAndFileManager.Duplicates;

/// <summary>Why a photo is the one to keep in a set of duplicates: the first rule that set it apart from the runner-up, or the user's choice.</summary>
internal enum KeeperReason
{
    /// <summary>The shot of a burst with the highest Laplacian variance, so the least blur.</summary>
    Sharpest,

    /// <summary>The most pixels.</summary>
    HighestResolution,

    /// <summary>It records the date it was taken, where the others' dates are estimated or missing.</summary>
    OriginalDate,

    /// <summary>The largest file, so the least compressed.</summary>
    LargestFile,

    /// <summary>Not in a downloads, messaging, wallpaper or screenshot folder (<see cref="KeeperRules.SecondHandFolders"/>).</summary>
    NotInDownloadsFolder,

    /// <summary>Taken first.</summary>
    EarliestTaken,

    /// <summary>The shortest absolute path.</summary>
    ShortestPath,

    /// <summary>Everything else ties, so the first absolute path in ordinal order.</summary>
    FirstPath,

    /// <summary>The user picked it.</summary>
    ChosenByUser
}

/// <summary>The photo to keep in a set and why.</summary>
/// <param name="Keeper">The photo to keep.</param>
/// <param name="Reason">Why it beat the others.</param>
internal sealed record KeeperSuggestion(Photo Keeper, KeeperReason Reason);

/// <summary>
/// Suggests which photo of a set of duplicates to keep. The rules apply in order and each only breaks the ties of those before it:
/// highest resolution; has its original EXIF date; largest file; not in a <see cref="SecondHandFolders"/> folder; earliest taken; shortest path; first path.
/// For a burst the sharpest shot wins first, and the rules above break ties.
/// </summary>
internal static class KeeperRules
{
    /// <summary>Folders whose copies are usually second-hand: matched case-insensitively against every folder of a photo's path, never its file name.</summary>
    public static readonly IReadOnlyList<string> SecondHandFolders = ["Downloads", "WhatsApp", "Wallpapers", "Screenshots", "Telegram", "Messenger"];

    // Each comparison is negative when its first photo is the better keeper.
    private static readonly (KeeperReason Reason, Comparison<Photo> Compare)[] Rules =
    [
        (KeeperReason.HighestResolution, (first, second) => Pixels(second).CompareTo(Pixels(first))),
        (KeeperReason.OriginalDate, (first, second) => HasOriginalDate(second).CompareTo(HasOriginalDate(first))),
        (KeeperReason.LargestFile, (first, second) => second.Size.CompareTo(first.Size)),
        (KeeperReason.NotInDownloadsFolder, (first, second) => InSecondHandFolder(first).CompareTo(InSecondHandFolder(second))),
        (KeeperReason.EarliestTaken, (first, second) => (first.DateTaken ?? DateTime.MaxValue).CompareTo(second.DateTaken ?? DateTime.MaxValue)),
        (KeeperReason.ShortestPath, (first, second) => PathOf(first).Length.CompareTo(PathOf(second).Length)),
        (KeeperReason.FirstPath, (first, second) => string.CompareOrdinal(PathOf(first), PathOf(second)))
    ];

    /// <summary>The photo to keep among <paramref name="photos"/> and the rule that chose it.</summary>
    /// <param name="photos">The set's photos; at least one.</param>
    /// <param name="sharpness">For a burst, each shot's Laplacian variance by item id; a shot without one ranks below every measured shot. <see langword="null"/> for any other set.</param>
    public static KeeperSuggestion Suggest(IReadOnlyList<Photo> photos, IReadOnlyDictionary<Guid, double>? sharpness = null)
    {
        (KeeperReason Reason, Comparison<Photo> Compare)[] rules = sharpness is null
            ? Rules
            : [(KeeperReason.Sharpest, (first, second) => Sharpness(second).CompareTo(Sharpness(first))), .. Rules];
        var ranked = photos.Order(Comparer<Photo>.Create((first, second) => rules.Select(rule => rule.Compare(first, second)).FirstOrDefault(order => order != 0))).ToList();
        var reason = ranked.Count < 2 ? KeeperReason.FirstPath : rules.FirstOrDefault(rule => rule.Compare(ranked[0], ranked[1]) != 0, (KeeperReason.FirstPath, null!)).Reason;

        return new KeeperSuggestion(ranked[0], reason);

        double Sharpness(Photo photo) => sharpness is not null && sharpness.TryGetValue(photo.ItemId, out var variance) ? variance : -1;
    }

    /// <summary>Whether any folder of the photo's path is one of <see cref="SecondHandFolders"/>.</summary>
    public static bool InSecondHandFolder(Photo photo)
        => PathOf(photo).Split('/', '\\').SkipLast(1).Any(folder => SecondHandFolders.Contains(folder, StringComparer.OrdinalIgnoreCase));

    private static long Pixels(Photo photo) => (long)(photo.Width ?? 0) * (photo.Height ?? 0);

    private static bool HasOriginalDate(Photo photo) => photo is { DateTaken: not null, DateTakenEstimated: false };

    private static string PathOf(Photo photo) => photo.LocalPath ?? photo.RelativePath;
}
