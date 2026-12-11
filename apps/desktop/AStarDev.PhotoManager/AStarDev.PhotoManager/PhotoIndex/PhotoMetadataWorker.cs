using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoManager.PhotoIndex;

/// <summary>
/// Reads the metadata of every photo whose <see cref="Photo.MetadataState"/> is <see cref="ProcessingState.Pending"/> and that is on disk, in the background.
/// It works in batches of <see cref="BatchSize"/> on one or two threads and commits each batch, so a stop or a pause loses at most the batch under way.
/// A pause takes effect after the batch under way. Photos that are not on disk stay pending until they are.
/// After reading everything it looks again every <see cref="IdleInterval"/>, which picks up photos the sync queued again because their content changed.
/// </summary>
internal sealed class PhotoMetadataWorker : BackgroundService
{
    /// <summary>The configuration key that sets how many threads read files: 1 or 2.</summary>
    public const string ThreadsKey = "PhotoIndex:MetadataThreads";

    /// <summary>How many photos are read and committed together.</summary>
    public const int BatchSize = 100;

    /// <summary>How long the worker waits before looking for more work once everything is read.</summary>
    public static readonly TimeSpan IdleInterval = TimeSpan.FromMinutes(1);

    private readonly PhotoDatabase database;
    private readonly TimeProvider time;
    private readonly ILogger<PhotoMetadataWorker> logger;
    private readonly Lock gate = new();
    private TaskCompletionSource resumed = Released();
    private bool migrated;

    /// <summary>Creates the worker.</summary>
    /// <param name="database">The photo index database.</param>
    /// <param name="threads">How many threads read files; clamped to 1 or 2.</param>
    /// <param name="time">Drives the idle interval; its local time zone dates photos that record no date.</param>
    /// <param name="logger">Receives counts and failures, never paths.</param>
    public PhotoMetadataWorker(PhotoDatabase database, int threads, TimeProvider time, ILogger<PhotoMetadataWorker> logger)
        => (this.database, Threads, this.time, this.logger) = (database, Math.Clamp(threads, 1, 2), time, logger);

    /// <summary>How many threads read files.</summary>
    public int Threads { get; }

    /// <summary>Whether the user paused the worker.</summary>
    public bool IsPaused => !resumed.Task.IsCompleted;

    /// <summary>The latest progress.</summary>
    public PhotoMetadataStatus Status { get; private set; } = PhotoMetadataStatus.Starting;

    /// <summary>Raised whenever <see cref="Status"/> changes, on the thread that changed it.</summary>
    public event Action<PhotoMetadataStatus>? StatusChanged;

    /// <summary>Stops reading after the batch under way, until <see cref="Resume"/>.</summary>
    public void Pause()
    {
        lock (gate)
        {
            if (IsPaused) return;

            resumed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        _ = Report(Status with { Paused = true });
    }

    /// <summary>Carries on reading after <see cref="Pause"/>.</summary>
    public void Resume()
    {
        lock (gate) _ = resumed.TrySetResult();

        _ = Report(Status with { Paused = false });
    }

    /// <summary>Reads every pending photo on disk, batch by batch, until none is left or the worker is paused. Migrates the database on first use.</summary>
    /// <returns>The final progress, also reported through <see cref="StatusChanged"/>. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public async Task<PhotoMetadataStatus> RunAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!migrated && await database.MigrateAsync(cancellationToken) is Fail<Unit, string> notMigrated) return Report(Failed(notMigrated.Error));

        migrated = true;
        var outcome = await Try.RunAsync(ReadPendingAsync, cancellationToken);

        return Report(outcome.Match(status => status, exception => Failed(exception.Message)));
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (true)
            {
                await resumed.Task.WaitAsync(stoppingToken);
                if (!(await RunAsync(stoppingToken)).Paused) await Task.Delay(IdleInterval, time, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The app is closing.
        }
    }

    private static TaskCompletionSource Released()
    {
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        released.SetResult();

        return released;
    }

    private async Task<PhotoMetadataStatus> ReadPendingAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            var (batch, pending) = await NextBatchAsync(cancellationToken);
            if (IsPaused) return new PhotoMetadataStatus(PhotoMetadataState.Reading, pending, Paused: true);
            if (batch.Count == 0) return new PhotoMetadataStatus(PhotoMetadataState.Idle, 0);

            _ = Report(new PhotoMetadataStatus(PhotoMetadataState.Reading, pending));
            var results = new Result<PhotoMetadata, MetadataNotRead>[batch.Count];
            await Parallel.ForAsync(0, batch.Count, new ParallelOptions { MaxDegreeOfParallelism = Threads, CancellationToken = cancellationToken }, (index, _) =>
            {
                results[index] = PhotoMetadataReader.Read(batch[index].LocalPath!, batch[index].ModifiedUtc, time.LocalTimeZone);

                return ValueTask.CompletedTask;
            });
            await CommitAsync(batch, results, cancellationToken);
        }
    }

    private async Task<(List<Work> Batch, long Pending)> NextBatchAsync(CancellationToken cancellationToken)
    {
        await using var context = database.CreateContext();
        var pending = context.Photos.Where(photo => photo.MetadataState == ProcessingState.Pending && photo.LocalPath != null);
        var batch = await pending.Take(BatchSize).Select(photo => new Work(photo.ItemId, photo.LocalPath, photo.LocalHash, photo.ModifiedUtc)).ToListAsync(cancellationToken);

        return (batch, await pending.LongCountAsync(cancellationToken));
    }

    private async Task CommitAsync(List<Work> batch, Result<PhotoMetadata, MetadataNotRead>[] results, CancellationToken cancellationToken)
    {
        await using var context = database.CreateContext();
        var ids = batch.Select(work => work.ItemId).ToList();
        var photos = await context.Photos.Where(photo => ids.Contains(photo.ItemId)).ToDictionaryAsync(photo => photo.ItemId, cancellationToken);
        var (read, notRead) = (0, 0);
        for (var index = 0; index < batch.Count; index++)
        {
            var work = batch[index];

            // The sync changed or dropped the photo while it was being read: what was read belongs to the old file, so leave the row for the next batch.
            if (!photos.TryGetValue(work.ItemId, out var photo) || photo.MetadataState != ProcessingState.Pending || photo.LocalHash != work.LocalHash || photo.LocalPath != work.LocalPath) continue;

            if (results[index] is Ok<PhotoMetadata, MetadataNotRead> ok)
            {
                Apply(photo, ok.Value);
                read++;
            }
            else
            {
                var problem = ((Fail<PhotoMetadata, MetadataNotRead>)results[index]).Error;
                (photo.MetadataState, photo.MetadataFailure) = (problem.State, problem.Reason);
                notRead++;
            }
        }

        _ = await context.SaveChangesAsync(cancellationToken);
        PhotoIndexLog.MetadataBatchRead(logger, read, notRead);
    }

    private static void Apply(Photo photo, PhotoMetadata metadata)
    {
        (photo.MetadataState, photo.MetadataFailure) = (ProcessingState.Done, null);
        (photo.DateTaken, photo.DateTakenOffsetMinutes, photo.DateTakenEstimated) = (metadata.DateTaken, metadata.DateTakenOffsetMinutes, metadata.DateTakenEstimated);
        (photo.Width, photo.Height, photo.Orientation, photo.CameraMake, photo.CameraModel) = (metadata.Width, metadata.Height, metadata.Orientation, metadata.CameraMake, metadata.CameraModel);
        (photo.Latitude, photo.Longitude, photo.SubSecondTime, photo.BurstId) = (metadata.Latitude, metadata.Longitude, metadata.SubSecondTime, metadata.BurstId);
    }

    private PhotoMetadataStatus Failed(string reason)
    {
        PhotoIndexLog.MetadataFailed(logger, reason);

        return new PhotoMetadataStatus(PhotoMetadataState.Failed, Status.Pending, IsPaused, reason);
    }

    private PhotoMetadataStatus Report(PhotoMetadataStatus status)
    {
        Status = status;
        StatusChanged?.Invoke(status);

        return status;
    }

    private sealed record Work(Guid ItemId, string? LocalPath, string? LocalHash, DateTimeOffset ModifiedUtc);
}
