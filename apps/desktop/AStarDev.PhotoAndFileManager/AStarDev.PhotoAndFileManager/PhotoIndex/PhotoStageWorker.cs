using System.Linq.Expressions;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;

namespace AStarDev.PhotoAndFileManager.PhotoIndex;

/// <summary>
/// Works one processing stage, such as reading metadata or hashing, through every photo the stage still has to do, in the background.
/// It works in batches of <see cref="BatchSize"/> on one or two threads and commits each batch, so a stop or a pause loses at most the batch under way.
/// A pause takes effect after the batch under way. After doing everything it looks again every <see cref="IdleInterval"/>, which picks up photos the sync queued again because their content changed.
/// A result is dropped when the sync changed the photo's file while it was being processed; the photo is done again in a later batch.
/// </summary>
internal abstract class PhotoStageWorker : BackgroundService
{
    /// <summary>How many photos are processed and committed together.</summary>
    public const int BatchSize = 100;

    /// <summary>How many batches to process before recounting the pending queue for progress.</summary>
    public const int PendingCountRefreshBatchInterval = 100;

    /// <summary>How long the worker waits before looking for more work once everything is done.</summary>
    public static readonly TimeSpan IdleInterval = TimeSpan.FromMinutes(1);

    private readonly PhotoDatabase database;
    private readonly TimeProvider time;
    private readonly Expression<Func<Photo, bool>> pending;
    private readonly Func<Photo, bool> isPending;
    private readonly Lock gate = new();
    private TaskCompletionSource resumed = Released();
    private bool migrated;
    private bool prepared;

    /// <summary>Creates the worker.</summary>
    /// <param name="database">The photo index database.</param>
    /// <param name="threads">How many threads process files; clamped to 1 or 2.</param>
    /// <param name="time">Drives the idle interval.</param>
    /// <param name="pending">Which photos the stage still has to do.</param>
    protected PhotoStageWorker(PhotoDatabase database, int threads, TimeProvider time, Expression<Func<Photo, bool>> pending)
        => (this.database, Threads, this.time, this.pending, isPending) = (database, Math.Clamp(threads, 1, 2), time, pending, pending.Compile());

    /// <summary>How many threads process files.</summary>
    public int Threads { get; }

    /// <summary>Drives the idle interval.</summary>
    protected TimeProvider Time => time;

    /// <summary>Whether the user paused the worker.</summary>
    public bool IsPaused => !resumed.Task.IsCompleted;

    /// <summary>The latest progress.</summary>
    public PhotoWorkerStatus Status { get; private set; } = PhotoWorkerStatus.Starting;

    /// <summary>Raised whenever <see cref="Status"/> changes, on the thread that changed it.</summary>
    public event Action<PhotoWorkerStatus>? StatusChanged;

    /// <summary>Stops work after the batch under way, until <see cref="Resume"/>.</summary>
    public void Pause()
    {
        lock (gate)
        {
            if (IsPaused) return;

            resumed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        _ = Report(Status with { Paused = true });
    }

    /// <summary>Carries on after <see cref="Pause"/>.</summary>
    public void Resume()
    {
        lock (gate) _ = resumed.TrySetResult();

        _ = Report(Status with { Paused = false });
    }

    /// <summary>Does every pending photo, batch by batch, until none is left or the worker is paused. Migrates the database on first use.</summary>
    /// <returns>The final progress, also reported through <see cref="StatusChanged"/>. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public async Task<PhotoWorkerStatus> RunAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!migrated && await database.MigrateAsync(cancellationToken) is Fail<Unit, string> notMigrated) return Report(Failed(notMigrated.Error));

        migrated = true;
        var outcome = await Try.RunAsync(WorkPendingAsync, cancellationToken);

        return Report(outcome.Match(status => status, exception => Failed(exception.Message)));
    }

    /// <summary>Gets ready to process photos, such as by downloading a model; runs once, before the first batch, and again on the next run when it fails.</summary>
    /// <returns><see cref="Unit"/>; or why the stage cannot work, shown to the user. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    protected virtual Task<Result<Unit, string>> PrepareAsync(CancellationToken cancellationToken) => Task.FromResult<Result<Unit, string>>(Unit.Instance);

    /// <summary>Processes one photo's file, on a worker thread.</summary>
    /// <param name="photo">A detached copy of the photo's row.</param>
    /// <returns>Writes the outcome into the photo's tracked row, and any rows of its own through the context, at commit and says whether the stage succeeded.</returns>
    protected abstract Func<Photo, PhotoIndexDbContext, bool> Process(Photo photo);

    /// <summary>Processes one photo's file like <see cref="Process"/>, for a stage that waits on something else, such as another program; calls <see cref="Process"/> unless overridden.</summary>
    /// <param name="photo">A detached copy of the photo's row.</param>
    /// <param name="cancellationToken">Stops the work when the app closes.</param>
    protected virtual Task<Func<Photo, PhotoIndexDbContext, bool>> ProcessAsync(Photo photo, CancellationToken cancellationToken) => Task.FromResult(Process(photo));

    /// <summary>Logs a committed batch.</summary>
    /// <param name="done">How many photos the stage did.</param>
    /// <param name="notDone">How many failed or were skipped.</param>
    protected abstract void LogBatch(int done, int notDone);

    /// <summary>Logs a failed run.</summary>
    /// <param name="reason">Why it failed.</param>
    protected abstract void LogFailure(string reason);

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

    private async Task<PhotoWorkerStatus> WorkPendingAsync(CancellationToken cancellationToken)
    {
        var count = 0L;
        var batchesSincePendingCount = PendingCountRefreshBatchInterval;
        while (true)
        {
            var refreshCount = batchesSincePendingCount >= PendingCountRefreshBatchInterval;
            var (batch, pending) = await NextBatchAsync(refreshCount, cancellationToken);
            if (pending is { } refreshedCount)
            {
                count = refreshedCount;
                batchesSincePendingCount = 0;
            }

            if (IsPaused) return new PhotoWorkerStatus(PhotoWorkerState.Working, count, Paused: true);
            if (batch.Count == 0) return new PhotoWorkerStatus(PhotoWorkerState.Idle, 0);

            if (!prepared)
            {
                _ = Report(new PhotoWorkerStatus(PhotoWorkerState.Preparing, count));
                if (await PrepareAsync(cancellationToken) is Fail<Unit, string> notPrepared) return Failed(notPrepared.Error);

                prepared = true;
            }

            _ = Report(new PhotoWorkerStatus(PhotoWorkerState.Working, count));
            var outcomes = new Func<Photo, PhotoIndexDbContext, bool>[batch.Count];
            await Parallel.ForAsync(0, batch.Count, new ParallelOptions { MaxDegreeOfParallelism = Threads, CancellationToken = cancellationToken }, async (index, token) => outcomes[index] = await ProcessAsync(batch[index], token));
            count = Math.Max(0, count - await CommitAsync(batch, outcomes, cancellationToken));
            batchesSincePendingCount++;
        }
    }

    private async Task<(List<Photo> Batch, long? Pending)> NextBatchAsync(bool refreshCount, CancellationToken cancellationToken)
    {
        await using var context = database.CreateContext($"{GetType().Name}.NextBatchAsync");
        var waiting = context.Photos.AsNoTracking().Where(photo => photo.LocalPath != null).Where(pending);
        var batch = await waiting.Take(BatchSize).ToListAsync(cancellationToken);

        return (batch, refreshCount ? await waiting.LongCountAsync(cancellationToken) : null);
    }

    private async Task<int> CommitAsync(List<Photo> batch, Func<Photo, PhotoIndexDbContext, bool>[] outcomes, CancellationToken cancellationToken)
    {
        await using var context = database.CreateContext($"{GetType().Name}.CommitAsync");
        var ids = batch.Select(work => work.ItemId).ToList();
        var photos = await context.Photos.Where(photo => ids.Contains(photo.ItemId)).ToDictionaryAsync(photo => photo.ItemId, cancellationToken);
        var (done, notDone) = (0, 0);
        for (var index = 0; index < batch.Count; index++)
        {
            var work = batch[index];

            // The sync changed or dropped the photo while it was being processed: the outcome belongs to the old file, so leave the row for the next batch.
            if (!photos.TryGetValue(work.ItemId, out var photo) || !isPending(photo) || photo.LocalHash != work.LocalHash || photo.LocalPath != work.LocalPath) continue;

            if (outcomes[index](photo, context)) done++;
            else notDone++;
        }

        _ = await context.SaveChangesAsync(cancellationToken);
        LogBatch(done, notDone);

        return done + notDone;
    }

    private PhotoWorkerStatus Failed(string reason)
    {
        LogFailure(reason);

        return new PhotoWorkerStatus(PhotoWorkerState.Failed, Status.Pending, IsPaused, reason);
    }

    private PhotoWorkerStatus Report(PhotoWorkerStatus status)
    {
        Status = status;
        StatusChanged?.Invoke(status);

        return status;
    }
}
