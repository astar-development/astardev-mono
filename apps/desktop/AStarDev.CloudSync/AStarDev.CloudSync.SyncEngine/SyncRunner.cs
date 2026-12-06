using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Errors;
using AStarDev.CloudSync.Observability;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AStarDev.CloudSync.SyncEngine;

/// <summary>
/// Runs the initial crawl of a job in the background, at most one run per job, then applies the provider's changes, moves the local folders of remotely renamed ones, plans the job into operations and removes the empty local folders of remotely deleted folders every
/// <see cref="DeltaPollingOptions.Interval"/> once every scope has crawled; a scope that failed is crawled again each round.
/// A job whose last plan succeeded is not planned again while <see cref="IPlanInputVersion"/> stands still; the folder cleanup runs every round.
/// Starting a job that already runs wakes it, so a scope added meanwhile crawls at once. Stops on request or when the process shuts down.
/// </summary>
public sealed class SyncRunner : IAsyncDisposable
{
    private readonly Dictionary<SyncJobId, RunningCrawl> running = [];
    private readonly ISyncJobStore jobs;
    private readonly InitialCrawler crawler;
    private readonly DeltaProcessingService deltas;
    private readonly SyncPlanner planner;
    private readonly RenamedFolderMover folderMover;
    private readonly RemovedFolderCleanup folderCleanup;
    private readonly DeltaPollingOptions options;
    private readonly TimeProvider timeProvider;
    private readonly ILogger<SyncRunner> logger;
    private readonly IPlanInputVersion planInputs;
    private bool paused;

    internal SyncRunner(
        ISyncJobStore jobs,
        InitialCrawler crawler,
        DeltaProcessingService deltas,
        SyncPlanner planner,
        RenamedFolderMover folderMover,
        RemovedFolderCleanup folderCleanup,
        IPlanInputVersion planInputs,
        IOptions<DeltaPollingOptions> options,
        TimeProvider timeProvider,
        ILogger<SyncRunner> logger)
    {
        this.jobs = jobs;
        this.crawler = crawler;
        this.deltas = deltas;
        this.planner = planner;
        this.folderMover = folderMover;
        this.folderCleanup = folderCleanup;
        this.planInputs = planInputs;
        this.options = options.Value;
        this.timeProvider = timeProvider;
        this.logger = logger;
    }

    /// <summary>Stops the crawl and delta polling of every job and waits for them to end. From the moment of the call <see cref="StartAsync"/> starts nothing, though it still succeeds. Safe to call twice.</summary>
    /// <param name="cancellationToken">Cancelling stops the waiting, not the pause.</param>
    public async Task PauseAsync(CancellationToken cancellationToken)
    {
        RunningCrawl[] crawls;
        lock (running)
        {
            paused = true;
            crawls = [.. running.Values];
        }

        foreach (var crawl in crawls) await crawl.Cancellation.CancelAsync();

        await Task.WhenAll(crawls.Select(crawl => Task.WhenAny(crawl.Task))).WaitAsync(cancellationToken);
    }

    /// <summary>Undoes <see cref="PauseAsync"/> once every crawl it cancelled has ended, so <see cref="StartAsync"/> crawls again. Starts nothing itself. Safe to call when not paused.</summary>
    /// <param name="cancellationToken">Cancelling stops the waiting and leaves the runner paused.</param>
    public async Task ResumeAsync(CancellationToken cancellationToken)
    {
        Task[] stopping;
        lock (running)
        {
            if (!paused) return;

            stopping = [.. running.Values.Select(crawl => Task.WhenAny(crawl.Task))];
        }

        await Task.WhenAll(stopping).WaitAsync(cancellationToken);
        lock (running) paused = false;
    }

    /// <summary>Starts crawling the job's selected scopes, continuing from the stored checkpoints. Returns before the crawl finishes; progress arrives through <see cref="ICrawlProgressSink"/>.</summary>
    /// <param name="syncJobId">The job to crawl.</param>
    /// <param name="cancellationToken">Cancelling abandons the start, not a crawl already running.</param>
    /// <returns>Success once the crawl runs, also when it was already running, in which case the next crawl round begins at once instead of after the polling interval, so calling twice is safe; <see cref="SyncJobNotFound"/> when the job does not exist; or <see cref="StorageFailed"/>. While paused
    /// (from <see cref="PauseAsync"/> until <see cref="ResumeAsync"/>) an existing job succeeds without being crawled.</returns>
    public async Task<Result<Unit, StoreError>> StartAsync(SyncJobId syncJobId, CancellationToken cancellationToken)
        => await jobs.GetAsync(syncJobId, cancellationToken) switch
        {
            Ok<SyncJob, StoreError> => Launch(syncJobId),
            Fail<SyncJob, StoreError> fail => new Fail<Unit, StoreError>(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    /// <summary>Stops the crawl of the job and waits for it to end. The stored checkpoint stays, so <see cref="StartAsync"/> continues where it stopped.</summary>
    /// <param name="syncJobId">The job to stop. Nothing happens when it is not running.</param>
    /// <param name="cancellationToken">Cancelling stops the waiting, not the stop; the crawl is already cancelled by then.</param>
    public async Task StopAsync(SyncJobId syncJobId, CancellationToken cancellationToken)
    {
        RunningCrawl? crawl;
        lock (running) running.TryGetValue(syncJobId, out crawl);
        if (crawl is null) return;

        await crawl.Cancellation.CancelAsync();
        await Task.WhenAny(crawl.Task).WaitAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        RunningCrawl[] crawls;
        lock (running) crawls = [.. running.Values];

        foreach (var crawl in crawls) await crawl.Cancellation.CancelAsync();

        await Task.WhenAll(crawls.Select(crawl => Task.WhenAny(crawl.Task)));
    }

    private Ok<Unit, StoreError> Launch(SyncJobId syncJobId)
    {
        lock (running)
        {
            if (paused) return new Ok<Unit, StoreError>(Unit.Instance);

            if (running.TryGetValue(syncJobId, out var current))
            {
                current.Wake();

                return new Ok<Unit, StoreError>(Unit.Instance);
            }

            SyncLog.SyncStarted(logger, syncJobId.Value);
            var cancellation = new CancellationTokenSource();
            var wake = new SemaphoreSlim(0, 1);
            running[syncJobId] = new RunningCrawl(cancellation, wake, Task.Run(() => RunAsync(syncJobId, wake, cancellation.Token), CancellationToken.None));
        }

        return new Ok<Unit, StoreError>(Unit.Instance);
    }

    private async Task RunAsync(SyncJobId syncJobId, SemaphoreSlim wake, CancellationToken cancellationToken)
    {
        SyncMetrics.Shared.JobStarted();
        using var scope = CorrelationScope.Begin(logger, syncJobId: syncJobId.Value.ToString());
        var completedLogged = false;
        long? planned = null;
        try
        {
            while (true)
            {
                var summary = await crawler.CrawlAsync(syncJobId, cancellationToken);
                EngineLog.CrawlEnded(logger, syncJobId.Value, summary);
                if (summary is Ok<CrawlSummary, StoreError> { Value: { ScopesFailed: 0 } crawled })
                {
                    if (!completedLogged) SyncLog.SyncCompleted(logger, syncJobId.Value, crawled.ScopesCompleted);

                    completedLogged = true;
                    await deltas.ProcessJobAsync(syncJobId, cancellationToken);
                    if (await MoveFoldersAsync(syncJobId, cancellationToken)) planned = await PlanAsync(syncJobId, planned, cancellationToken);
                }

                await SleepAsync(wake, cancellationToken);
            }
        }
        finally
        {
            SyncMetrics.Shared.JobStopped();
            lock (running) running.Remove(syncJobId);
        }
    }

    // False while a renamed folder is still to be moved: planning would judge items by paths the disk does not have yet.
    private async Task<bool> MoveFoldersAsync(SyncJobId syncJobId, CancellationToken cancellationToken)
    {
        var moved = await folderMover.RunAsync(syncJobId, cancellationToken);
        if (moved is Fail<bool, StoreError> failure) EngineLog.FolderMovesFailed(logger, syncJobId.Value, failure.Error.Value, ErrorInfo.CodeOf(failure.Error.Value));

        return moved is Ok<bool, StoreError> { Value: true };
    }

    // Returns the input version the job's plan is current for, or null when the next round has to plan whatever the version says.
    private async Task<long?> PlanAsync(SyncJobId syncJobId, long? planned, CancellationToken cancellationToken)
    {
        // Read before planning: a write while the plan runs, the plan's own included, leaves the version behind, so the next round plans again.
        var version = planInputs.Version;
        if (version != planned && await planner.PlanAsync(syncJobId, cancellationToken) is Fail<PlanSummary, StoreError> failure)
        {
            EngineLog.PlanningAfterCrawlFailed(logger, syncJobId.Value, failure.Error.Value, ErrorInfo.CodeOf(failure.Error.Value));

            return null;
        }

        if (await folderCleanup.RunAsync(syncJobId, cancellationToken) is Fail<Unit, StoreError> cleanup) EngineLog.FolderCleanupFailed(logger, syncJobId.Value, cleanup.Error.Value, ErrorInfo.CodeOf(cleanup.Error.Value));

        return version;
    }

    private async Task SleepAsync(SemaphoreSlim wake, CancellationToken cancellationToken)
    {
        using var sleep = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var elapsed = Task.Delay(options.Interval > TimeSpan.Zero ? options.Interval : TimeSpan.FromSeconds(1), timeProvider, sleep.Token);
        await Task.WhenAny(elapsed, wake.WaitAsync(sleep.Token));
        await sleep.CancelAsync();
        cancellationToken.ThrowIfCancellationRequested();
    }

    private sealed record RunningCrawl(CancellationTokenSource Cancellation, SemaphoreSlim WakeSignal, Task Task)
    {
        public void Wake()
        {
            if (WakeSignal.CurrentCount == 0) WakeSignal.Release();
        }
    }
}
