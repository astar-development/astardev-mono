using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Duplicates;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoAndFileManager.Cleanup;

/// <summary>The kinds of clutter the clean-up review lists, one tab each.</summary>
internal enum CleanupKind
{
    /// <summary>Screenshots, by <see cref="ScreenshotRules"/>.</summary>
    Screenshots,

    /// <summary>Blurry or accidental shots: low sharpness, or nearly all black or white.</summary>
    Blurry,

    /// <summary>Large videos: big files, or many bytes per minute.</summary>
    LargeVideos
}

/// <summary>Why a file is listed as clutter.</summary>
internal enum CleanupReason
{
    /// <summary>A screenshot by its name.</summary>
    ScreenshotName,

    /// <summary>A screenshot by its folder.</summary>
    ScreenshotFolder,

    /// <summary>A PNG at a screen size with no camera.</summary>
    ScreenshotSize,

    /// <summary>A screenshot by its AI tag.</summary>
    ScreenshotTag,

    /// <summary>Sharpness below the threshold.</summary>
    Blurry,

    /// <summary>Nearly all black.</summary>
    TooDark,

    /// <summary>Nearly all white.</summary>
    TooBright,

    /// <summary>A video file at least the size threshold.</summary>
    LargeVideo,

    /// <summary>A video with at least the bytes-per-minute threshold.</summary>
    HighBitrateVideo
}

/// <summary>What counts as clutter; the user adjusts it on the clean-up screen.</summary>
/// <param name="SharpnessBelow">A photo less sharp than this is blurry (variance of the Laplacian at 1024 pixels).</param>
/// <param name="ExposureShare">A photo with at least this share of nearly black, or nearly white, pixels is badly exposed.</param>
/// <param name="VideoBytes">A video at least this large is large.</param>
/// <param name="VideoBytesPerMinute">A video with at least this many bytes per minute is large for its length.</param>
internal sealed record CleanupThresholds(double SharpnessBelow, float ExposureShare, long VideoBytes, long VideoBytesPerMinute)
{
    /// <summary>The thresholds the screen starts with.</summary>
    public static readonly CleanupThresholds Default = new(40, 0.9f, 500L * 1000 * 1000, 300L * 1000 * 1000);
}

/// <summary>One file of clutter.</summary>
/// <param name="Photo">The photo or video.</param>
/// <param name="Reason">Why it is clutter.</param>
/// <param name="Listed">Whether it is on the removal list.</param>
internal sealed record CleanupItem(Photo Photo, CleanupReason Reason, bool Listed);

/// <summary>How many files a tab lists and how much space they take.</summary>
/// <param name="Files">How many files.</param>
/// <param name="Bytes">Their size together.</param>
internal sealed record CleanupTotals(int Files, long Bytes);

/// <summary>
/// Reads the clean-up review: screenshots, blurry or badly exposed shots and large videos, largest first so the most space comes first.
/// Files the user kept (<see cref="PhotoMark.NotClutter"/>) are left out for good; files they listed (<see cref="PhotoMark.OnCleanupList"/>) make the removal list,
/// exported in the duplicate review's format (<see cref="RemovalList"/>). Nothing is ever deleted.
/// </summary>
/// <param name="database">The photo index.</param>
internal sealed class CleanupReview(PhotoDatabase database)
{
    /// <summary>A page of a tab, largest first.</summary>
    public Task<Result<IReadOnlyList<CleanupItem>, string>> PageAsync(CleanupKind kind, CleanupThresholds thresholds, int skip, int take, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            var photos = await Clutter(context, kind, thresholds).OrderByDescending(photo => photo.Size).ThenBy(photo => photo.ItemId).Skip(skip).Take(take).ToListAsync(token);
            var ids = photos.Select(photo => photo.ItemId).ToList();
            var listed = (await context.PhotoMarks.Where(mark => ids.Contains(mark.ItemId) && mark.OnCleanupList).Select(mark => mark.ItemId).ToListAsync(token)).ToHashSet();

            return (IReadOnlyList<CleanupItem>)[.. photos.Select(photo => new CleanupItem(photo, Reason(kind, photo, thresholds), listed.Contains(photo.ItemId)))];
        }, cancellationToken);

    /// <summary>How many files a tab lists and their size together.</summary>
    public Task<Result<CleanupTotals, string>> TotalsAsync(CleanupKind kind, CleanupThresholds thresholds, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            var query = Clutter(context, kind, thresholds);

            return new CleanupTotals(await query.CountAsync(token), await query.SumAsync(photo => photo.Size, token));
        }, cancellationToken);

    /// <summary>Keeps files: they are not clutter, and stay off every tab and the list.</summary>
    public Task<Result<Unit, string>> KeepAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken)
        => MarkAsync(itemIds, mark => (mark.NotClutter, mark.OnCleanupList) = (true, false), cancellationToken);

    /// <summary>Puts files on the removal list, or with <paramref name="listed"/> false takes them off.</summary>
    public Task<Result<Unit, string>> ListAsync(IReadOnlyCollection<Guid> itemIds, bool listed, CancellationToken cancellationToken)
        => MarkAsync(itemIds, mark => mark.OnCleanupList = listed, cancellationToken);

    /// <summary>The removal list: every listed file, with its kind and reason under the thresholds given.</summary>
    public Task<Result<RemovalList, string>> RemovalListAsync(CleanupThresholds thresholds, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            var listed = await context.Photos.AsNoTracking().Where(photo => context.PhotoMarks.Any(mark => mark.ItemId == photo.ItemId && mark.OnCleanupList && !mark.NotClutter))
                .OrderByDescending(photo => photo.Size).ThenBy(photo => photo.ItemId).ToListAsync(token);

            return new RemovalList([.. listed.Select(photo =>
            {
                var kind = KindOf(photo);

                return new RemovalEntry(photo.LocalPath ?? photo.RelativePath, photo.AccountName, photo.Size, kind.ToString(), string.Empty, Reason(kind, photo, thresholds).ToString());
            })]);
        }, cancellationToken);

    private static IQueryable<Photo> Clutter(PhotoIndexDbContext context, CleanupKind kind, CleanupThresholds thresholds)
    {
        var photos = context.Photos.AsNoTracking().Where(photo => photo.LocalPath != null && !context.PhotoMarks.Any(mark => mark.ItemId == photo.ItemId && mark.NotClutter));
        return kind switch
        {
            CleanupKind.Screenshots => photos.Where(photo => photo.ScreenshotRule != null),
            CleanupKind.Blurry => photos.Where(photo => !photo.IsVideo && photo.QualityState == ProcessingState.Done
                && (photo.Sharpness < thresholds.SharpnessBelow || photo.DarkShare >= thresholds.ExposureShare || photo.BrightShare >= thresholds.ExposureShare)),
            _ => photos.Where(photo => photo.IsVideo
                && (photo.Size >= thresholds.VideoBytes || (photo.DurationSeconds > 0 && photo.Size / (photo.DurationSeconds / 60) >= thresholds.VideoBytesPerMinute)))
        };
    }

    private static CleanupKind KindOf(Photo photo)
        => photo.IsVideo ? CleanupKind.LargeVideos : photo.ScreenshotRule is not null ? CleanupKind.Screenshots : CleanupKind.Blurry;

    private static CleanupReason Reason(CleanupKind kind, Photo photo, CleanupThresholds thresholds)
        => kind switch
        {
            CleanupKind.Screenshots => photo.ScreenshotRule switch
            {
                ScreenshotRule.Name => CleanupReason.ScreenshotName,
                ScreenshotRule.Folder => CleanupReason.ScreenshotFolder,
                ScreenshotRule.ScreenSize => CleanupReason.ScreenshotSize,
                _ => CleanupReason.ScreenshotTag
            },
            CleanupKind.Blurry => photo.DarkShare >= thresholds.ExposureShare ? CleanupReason.TooDark
                : photo.BrightShare >= thresholds.ExposureShare ? CleanupReason.TooBright : CleanupReason.Blurry,
            _ => photo.Size >= thresholds.VideoBytes ? CleanupReason.LargeVideo : CleanupReason.HighBitrateVideo
        };

    private Task<Result<Unit, string>> MarkAsync(IReadOnlyCollection<Guid> itemIds, Action<PhotoMark> change, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            var marks = await context.PhotoMarks.Where(mark => itemIds.Contains(mark.ItemId)).ToDictionaryAsync(mark => mark.ItemId, token);
            foreach (var itemId in itemIds.Distinct())
            {
                var mark = marks.GetValueOrDefault(itemId) ?? context.PhotoMarks.Add(new PhotoMark { ItemId = itemId }).Entity;
                change(mark);
                if (mark is { Favourite: false, NeverShow: false, NotClutter: false, OnCleanupList: false }) _ = context.PhotoMarks.Remove(mark);
            }

            _ = await context.SaveChangesAsync(token);

            return Unit.Instance;
        }, cancellationToken);
}
