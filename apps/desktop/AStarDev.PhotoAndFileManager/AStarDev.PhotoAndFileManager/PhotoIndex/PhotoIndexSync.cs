using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.Daemon;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.PhotoIndex;

/// <summary>
/// Keeps the photo index in step with the daemon's image files, on start and then every interval, in the background.
/// The first run lists every image file; later runs ask only for what changed since the first page of the last complete run, and drop the items the daemon says were removed.
/// When the daemon asks for a full resync, the run lists everything again and drops every photo it did not see.
/// Each page is committed with the run's progress, so a run cut short by a stop or a failure carries on where it was. A photo whose hash changed is queued for processing again.
/// Each run opens its own connection and closes it again; when the daemon is down the run reports it and tries again after <see cref="DaemonConnection.RetryInterval"/>.
/// </summary>
/// <param name="database">The photo index database.</param>
/// <param name="create">Creates a new, unconnected IPC client.</param>
/// <param name="interval">How long between runs.</param>
/// <param name="time">Drives the interval.</param>
/// <param name="logger">Receives counts and failures, never paths.</param>
/// <param name="classifier">Tags new and renamed files after each page.</param>
internal sealed class PhotoIndexSync(
    PhotoDatabase database, Func<IIpcClient> create, TimeSpan interval, TimeProvider time, ILogger<PhotoIndexSync> logger, PendingFileClassifier? classifier = null) : BackgroundService
{
    /// <summary>The configuration key that sets the interval between runs, such as <c>00:05:00</c>.</summary>
    public const string IntervalKey = "PhotoIndex:SyncInterval";

    /// <summary>The most files asked for per page; the daemon may send fewer.</summary>
    public const int PageSize = 1000;

    /// <summary>The interval between runs when <see cref="IntervalKey"/> is not set.</summary>
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromMinutes(5);

    private bool migrated;

    /// <summary>The latest progress.</summary>
    public PhotoIndexStatus Status { get; private set; } = PhotoIndexStatus.Starting;

    /// <summary>Raised on a background thread whenever <see cref="Status"/> changes.</summary>
    public event Action<PhotoIndexStatus>? StatusChanged;

    /// <summary>Brings the index up to date once: migrates the database on first use, then lists the daemon's image files.</summary>
    /// <returns>The final progress, also reported through <see cref="StatusChanged"/>. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public async Task<PhotoIndexStatus> RunAsync(CancellationToken cancellationToken)
    {
        if (!migrated && await database.MigrateAsync(cancellationToken) is Fail<Unit, string> notMigrated) return Report(Failed(notMigrated.Error, 0, null));

        migrated = true;
        var outcome = await Try.RunAsync(SyncAsync, cancellationToken);

        return Report(outcome.Match(status => status, exception => Failed(ExceptionReason(exception), Status.Indexed, Status.Total)));
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(interval, time);
        try
        {
            do
            {
                timer.Period = (await RunAsync(stoppingToken)).State == PhotoIndexState.Unavailable ? DaemonConnection.RetryInterval : interval;
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The app is closing.
        }
    }

    private async Task<PhotoIndexStatus> SyncAsync(CancellationToken cancellationToken)
    {
        var (run, indexed) = await LoadAsync(cancellationToken);
        if (await DaemonConnection.OpenAsync(create, cancellationToken) is not Ok<IIpcClient, IpcError> opened)
        {
            PhotoIndexLog.DaemonUnavailable(logger);

            return new PhotoIndexStatus(PhotoIndexState.Unavailable, indexed, null);
        }

        await using var client = opened.Value;
        _ = Report(new PhotoIndexStatus(PhotoIndexState.Syncing, indexed, null));
        while (true)
        {
            var answer = await client.QueryAsync(new ListImageFiles(run.AfterItemId, run.SinceChange, PageSize, IncludeVideos: true, IncludeOtherFiles: true), cancellationToken);
            if (answer is Fail<ImageFilePage, IpcError> failed) return Unreachable(failed.Error, indexed, null);

            var page = ((Ok<ImageFilePage, IpcError>)answer).Value;
            if (page.FullResyncRequired)
            {
                // A full listing is never refused, so asking again without a cursor cannot loop; refusing one would otherwise drop every photo.
                if (run.SinceChange is null) return Failed("CloudSync refused a full listing.", indexed, null);

                PhotoIndexLog.FullResyncRequired(logger);
                run = run.StartFull();
                continue;
            }

            (run, indexed) = await CommitAsync(run, page, cancellationToken);
            if (classifier is not null) await classifier.RunAsync(cancellationToken);

            if (page.NextAfterItemId is null)
            {
                PhotoIndexLog.Synced(logger, indexed);

                return new PhotoIndexStatus(PhotoIndexState.UpToDate, indexed, null);
            }

            _ = Report(new PhotoIndexStatus(PhotoIndexState.Syncing, indexed, null));
        }
    }

    private async Task<(Run Run, long Indexed)> LoadAsync(CancellationToken cancellationToken)
    {
        await using var context = database.CreateContext();
        var state = await context.SyncState.SingleOrDefaultAsync(cancellationToken) ?? new PhotoIndexSyncState();
        var run = state.RunChangeCursor is null
            ? new Run(state.ChangeCursor, null, null, state.RunNumber)
            : new Run(state.RunSinceChange, state.RunAfterItemId, state.RunChangeCursor, state.RunNumber);

        return (run.SinceChange is null && run.Cursor is null ? run.StartFull() : run, await context.Photos.LongCountAsync(cancellationToken));
    }

    // Commits one page and the run's progress together, so a restart carries on after the last committed page.
    private async Task<(Run Run, long Indexed)> CommitAsync(Run run, ImageFilePage page, CancellationToken cancellationToken)
    {
        var ids = page.Files.Select(file => file.ItemId).ToList();
        var nextRun = run with { Cursor = run.Cursor ?? page.ChangeCursor, AfterItemId = page.NextAfterItemId };
        var complete = page.NextAfterItemId is null;
        var removed = page.RemovedItemIds.ToList();
        await using var context = database.CreateContext();
        // Immediate, not deferred: a deferred read-then-write fails at once (SQLITE_BUSY_SNAPSHOT) whenever a worker commits in between; immediate waits for the lock.
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        // A photo renamed to another kind of file starts afresh, so its faces, tags and dates go with it; only the terms the user gave it stay.
        var others = page.Files.Where(file => file.Kind == FileKind.Other).Select(file => file.ItemId).ToList();
        var kept = new Dictionary<Guid, List<long>>();
        if (others.Count > 0)
        {
            var renamed = context.Photos.Where(photo => others.Contains(photo.ItemId));
            kept = (await (from photo in renamed join tag in context.FileTags on photo.FileKey equals tag.FileKey where tag.Origin == TagOrigin.User select new { photo.ItemId, tag.TermKey }).ToListAsync(cancellationToken))
                .GroupBy(tag => tag.ItemId, tag => tag.TermKey).ToDictionary(tags => tags.Key, tags => tags.ToList());
            _ = await renamed.ExecuteDeleteAsync(cancellationToken);
        }

        var existing = await context.Photos.IgnoreQueryFilters().Where(photo => ids.Contains(photo.ItemId)).ToDictionaryAsync(photo => photo.ItemId, cancellationToken);
        foreach (var file in page.Files)
        {
            if (!existing.TryGetValue(file.ItemId, out var photo)) photo = context.Photos.Add(new Photo { ItemId = file.ItemId }).Entity;
            Copy(file, photo, run.Number);
        }

        var state = await context.SyncState.SingleOrDefaultAsync(cancellationToken) ?? context.SyncState.Add(new PhotoIndexSyncState()).Entity;
        (state.RunNumber, state.ChangeCursor) = (nextRun.Number, complete ? nextRun.Cursor : state.ChangeCursor);
        (state.RunChangeCursor, state.RunSinceChange, state.RunAfterItemId) = complete
            ? (null, null, null)
            : (nextRun.Cursor, nextRun.SinceChange, nextRun.AfterItemId);
        _ = await context.SaveChangesAsync(cancellationToken);
        if (kept.Count > 0)
        {
            // Put back once the files are saved, because a file added again has another key.
            context.FileTags.AddRange(context.Photos.Local.Where(photo => kept.ContainsKey(photo.ItemId))
                .SelectMany(photo => kept[photo.ItemId], (photo, termKey) => new FileTag { FileKey = photo.FileKey, TermKey = termKey, Origin = TagOrigin.User }));
            _ = await context.SaveChangesAsync(cancellationToken);
        }

        if (removed.Count > 0) _ = await context.Photos.IgnoreQueryFilters().Where(photo => removed.Contains(photo.ItemId)).ExecuteDeleteAsync(cancellationToken);
        if (complete && run.SinceChange is null) _ = await context.Photos.IgnoreQueryFilters().Where(photo => photo.ListedInRun != nextRun.Number).ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return (nextRun, await context.Photos.LongCountAsync(cancellationToken));
    }

    private static void Copy(ImageFileView file, Photo photo, long run)
    {
        if (photo.LocalHash != file.LocalHash)
        {
            (photo.MetadataState, photo.MetadataFailure) = (ProcessingState.Pending, null);
            (photo.PerceptualHashState, photo.PerceptualHashFailure) = (ProcessingState.Pending, null);
            (photo.ClipState, photo.ClipFailure) = (ProcessingState.Pending, null);
            (photo.FaceState, photo.FaceFailure) = (ProcessingState.Pending, null);
            (photo.QualityState, photo.QualityFailure) = (ProcessingState.Pending, null);
            photo.ScreenshotChecked = false;
            photo.EventChecked = false;
            photo.PairsFound = false;
        }

        if (photo.RelativePath != file.RelativePath) photo.ClassificationPending = true;

        (photo.AccountId, photo.AccountName, photo.RelativePath, photo.LocalPath, photo.Size) = (file.AccountId, file.AccountName, file.RelativePath, file.LocalPath, file.Size);
        (photo.LocalHash, photo.ModifiedUtc, photo.FirstSeenUtc, photo.ListedInRun) = (file.LocalHash, file.ModifiedUtc, file.FirstSeenUtc, run);
        photo.IsVideo = VideoExtensions.IsVideo(file.RelativePath);
        photo.Kind = photo.IsVideo ? FileKind.Video : file.Kind;
    }

    private PhotoIndexStatus Unreachable(IpcError error, long indexed, long? total)
    {
        if (error is HandlerFailed failed) return Failed(failed.Message, indexed, total);

        PhotoIndexLog.DaemonUnavailable(logger);

        return new PhotoIndexStatus(PhotoIndexState.Unavailable, indexed, null);
    }

    private PhotoIndexStatus Failed(string reason, long indexed, long? total)
    {
        PhotoIndexLog.SyncFailed(logger, reason);

        return new PhotoIndexStatus(PhotoIndexState.Failed, indexed, total, reason);
    }

    /// <summary>Returns the most specific database failure, including SQLite's error code when available.</summary>
    internal static string ExceptionReason(Exception exception)
    {
        while (exception.InnerException is { } inner) exception = inner;

        return exception is SqliteException sqlite
            ? $"SQLite error {sqlite.SqliteErrorCode} (extended {sqlite.SqliteExtendedErrorCode}): {sqlite.Message}"
            : $"{exception.GetType().Name}: {exception.Message}";
    }

    private PhotoIndexStatus Report(PhotoIndexStatus status)
    {
        Status = status;
        StatusChanged?.Invoke(status);

        return status;
    }

    /// <summary>A listing under way.</summary>
    /// <param name="SinceChange">The cursor it asks from; <see langword="null"/> for a full listing.</param>
    /// <param name="AfterItemId">Where it carries on.</param>
    /// <param name="Cursor">Its first page's change cursor, once a page is committed.</param>
    /// <param name="Number">The number of the latest full listing.</param>
    private sealed record Run(long? SinceChange, Guid? AfterItemId, long? Cursor, long Number)
    {
        public Run StartFull() => new(null, null, null, Number + 1);
    }
}
