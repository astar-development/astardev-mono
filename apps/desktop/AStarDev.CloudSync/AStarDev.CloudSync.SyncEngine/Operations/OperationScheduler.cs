using System.Globalization;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Errors;
using AStarDev.CloudSync.Observability;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AStarDev.CloudSync.SyncEngine;

/// <summary>
/// Runs queued operations through <see cref="IOperationExecutor"/>, retrying failures with exponential back-off and dead-lettering the ones that run out of attempts.
/// It runs one worker for every account with pending or running operations plus the <see cref="SettingNames.ExtraParallelOperations"/> budget, and matches that number to the queue and the setting every poll interval, with no restart.
/// A worker no longer needed stops once its current operation ends.
/// </summary>
public sealed class OperationScheduler(IOperationStore store, ISettingsStore settings, IOperationExecutor executor, IOptions<OperationSchedulerOptions> options, TimeProvider timeProvider, ILogger<OperationScheduler> logger) : IAsyncDisposable
{
    private const int DefaultExtraParallelOperations = 4;
    private readonly Lock gate = new();
    private readonly QueueMetrics metrics = new();
    private readonly HashSet<SyncJobId> held = [];
    private readonly Dictionary<SyncJobId, PauseState> paused = [];
    private readonly Dictionary<SyncJobId, SemaphoreSlim> pauseGates = [];
    private readonly Dictionary<OperationId, (SyncJobId Job, TaskCompletionSource Done)> executing = [];
    private readonly Dictionary<int, Task> workers = [];
    private CancellationTokenSource? cancellation;
    private Task supervisor = Task.CompletedTask;
    private int wanted;
    private bool pausedAll;

    /// <summary>Starts matching the workers to the work. Calling it again while running does nothing.</summary>
    public void Start()
    {
        lock (gate)
        {
            if (cancellation is not null) return;

            var source = new CancellationTokenSource();
            cancellation = source;
            supervisor = Task.Run(() => SuperviseAsync(source), CancellationToken.None);
        }
    }

    /// <summary>Cancels the workers and waits for them to end; an operation being executed stays running. Safe to call twice or before <see cref="Start"/>.</summary>
    /// <param name="cancellationToken">Cancelling stops the waiting, not the stop.</param>
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        CancellationTokenSource? source;
        Task[] running;
        lock (gate)
        {
            source = cancellation;
            running = [supervisor, .. workers.Values];
            cancellation = null;
            workers.Clear();
            wanted = 0;
        }

        if (source is null) return;

        await source.CancelAsync();
        await Task.WhenAll(running.Select(worker => Task.WhenAny(worker))).WaitAsync(cancellationToken);
        source.Dispose();
    }

    /// <summary>Stops running operations of the job and waits for the ones already being executed to end, so the job can be removed. Operations of the job claimed while it is held are left running and not executed.</summary>
    /// <param name="syncJobId">The job to hold. Holding it twice is safe.</param>
    /// <param name="cancellationToken">Cancelling stops the waiting, not the hold; call <see cref="Release"/> to undo it.</param>
    public async Task HoldAsync(SyncJobId syncJobId, CancellationToken cancellationToken)
    {
        Task[] running;
        lock (gate)
        {
            held.Add(syncJobId);
            running = [.. executing.Values.Where(entry => entry.Job == syncJobId).Select(entry => entry.Done.Task)];
        }

        await Task.WhenAll(running).WaitAsync(cancellationToken);
    }

    /// <summary>Pauses starting operations for one job and waits for its current operations to finish.</summary>
    /// <param name="syncJobId">The job to pause.</param>
    /// <param name="cancellationToken">Cancelling stops the wait and removes this pause request.</param>
    public async Task PauseJobAsync(SyncJobId syncJobId, CancellationToken cancellationToken)
    {
        SemaphoreSlim pauseGate;
        lock (gate)
        {
            if (pauseGates.TryGetValue(syncJobId, out var current)) pauseGate = current;
            else pauseGates.Add(syncJobId, pauseGate = new SemaphoreSlim(1, 1));
        }

        await pauseGate.WaitAsync(cancellationToken);

        Task[] running;
        lock (gate)
        {
            paused.Add(syncJobId, new PauseState());
            running = [.. executing.Values.Where(entry => entry.Job == syncJobId).Select(entry => entry.Done.Task)];
        }

        try
        {
            await Task.WhenAll(running).WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            ResumeJob(syncJobId);
            throw;
        }
    }

    /// <summary>Stops starting operations for every job, including jobs added later. Operations already being executed finish; nothing further is claimed. Safe to call twice.</summary>
    public void Pause()
    {
        lock (gate) pausedAll = true;
    }

    /// <summary>Undoes <see cref="Pause"/>. Jobs held by <see cref="HoldAsync"/> or paused by <see cref="PauseJobAsync"/> stay so. Safe to call when not paused.</summary>
    public void Resume()
    {
        lock (gate) pausedAll = false;
    }

    /// <summary>Whether <see cref="Pause"/> was called and not yet undone by <see cref="Resume"/>.</summary>
    public bool IsPaused
    {
        get
        {
            lock (gate) return pausedAll;
        }
    }

    /// <summary>Resumes operations for a job paused by <see cref="PauseJobAsync"/>.</summary>
    /// <param name="syncJobId">The job to resume.</param>
    public void ResumeJob(SyncJobId syncJobId)
    {
        SemaphoreSlim pauseGate;
        lock (gate)
        {
            if (!paused.TryGetValue(syncJobId, out var state)) return;

            paused.Remove(syncJobId);
            state.Resumed.TrySetResult();
            pauseGate = pauseGates[syncJobId];
        }

        pauseGate.Release();
    }

    /// <summary>Lets operations of a job held by <see cref="HoldAsync"/> run again. Safe to call for a job that is not held.</summary>
    /// <param name="syncJobId">The job to release.</param>
    public void Release(SyncJobId syncJobId)
    {
        lock (gate) held.Remove(syncJobId);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await StopAsync(CancellationToken.None);
        metrics.Dispose();
    }

    /// <summary>Claims one due operation, executes it and records the outcome.</summary>
    /// <param name="cancellationToken">Cancelling surfaces as <see cref="OperationCanceledException"/>; a claimed operation is then left running.</param>
    /// <returns><see langword="true"/> when an operation was processed, <see langword="false"/> when none was due, or the <see cref="StoreError"/> that stopped the queue.</returns>
    public async Task<Result<bool, StoreError>> RunOnceAsync(CancellationToken cancellationToken)
    {
        var outcome = await ProcessAsync(cancellationToken);
        if (await store.CountByStatusAsync(cancellationToken) is Ok<IReadOnlyDictionary<OperationStatus, int>, StoreError> counts) metrics.UpdateDepth(counts.Value);

        return outcome;
    }

    private async Task<Result<bool, StoreError>> ProcessAsync(CancellationToken cancellationToken)
    {
        if (IsPaused) return new Ok<bool, StoreError>(false);

        var claimed = await store.ClaimNextAsync(timeProvider.GetUtcNow(), 1, cancellationToken);

        return claimed switch
        {
            Ok<IReadOnlyList<Operation>, StoreError> ok => ok.Value.Count == 0 ? new Ok<bool, StoreError>(false) : await ExecuteUnlessHeldAsync(ok.Value[0], cancellationToken),
            Fail<IReadOnlyList<Operation>, StoreError> fail => new Fail<bool, StoreError>(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    private async Task SuperviseAsync(CancellationTokenSource source)
    {
        while (!source.IsCancellationRequested)
        {
            switch (await WorkerTargetAsync(source.Token))
            {
                case Ok<int, StoreError> target:
                    Resize(target.Value, source);
                    break;
                case Fail<int, StoreError> fail:
                    EngineLog.QueueUnavailable(logger, fail.Error.Value, ErrorInfo.CodeOf(fail.Error.Value));
                    break;
            }

            await Task.Delay(options.Value.PollInterval, timeProvider, source.Token);
        }
    }

    private async Task<Result<int, StoreError>> WorkerTargetAsync(CancellationToken cancellationToken)
        => await store.CountByJobAndStatusAsync(cancellationToken) switch
        {
            Ok<IReadOnlyDictionary<SyncJobId, IReadOnlyDictionary<OperationStatus, int>>, StoreError> counts => new Ok<int, StoreError>(AccountsWithWork(counts.Value) + await ExtraParallelOperationsAsync(cancellationToken)),
            Fail<IReadOnlyDictionary<SyncJobId, IReadOnlyDictionary<OperationStatus, int>>, StoreError> fail => new Fail<int, StoreError>(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    private static int AccountsWithWork(IReadOnlyDictionary<SyncJobId, IReadOnlyDictionary<OperationStatus, int>> counts)
        => counts.Values.Count(byStatus => byStatus.GetValueOrDefault(OperationStatus.Pending) + byStatus.GetValueOrDefault(OperationStatus.Running) > 0);

    private async Task<int> ExtraParallelOperationsAsync(CancellationToken cancellationToken)
    {
        var saved = await settings.GetAllAsync(cancellationToken);

        return saved is Ok<IReadOnlyDictionary<string, string>, StoreError> ok ? ExtraOrDefault(ok.Value.GetValueOrDefault(SettingNames.ExtraParallelOperations, string.Empty)) : DefaultExtraParallelOperations;
    }

    private static int ExtraOrDefault(string value)
        => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var extra) && SettingNames.ExtraParallelOperationsAllowedValues.Contains(extra) ? extra : DefaultExtraParallelOperations;

    private void Resize(int target, CancellationTokenSource source)
    {
        lock (gate)
        {
            if (cancellation != source) return;

            wanted = target;
            foreach (var slot in Enumerable.Range(0, target).Where(slot => !workers.TryGetValue(slot, out var worker) || worker.IsCompleted))
                workers[slot] = Task.Run(() => WorkAsync(slot, source.Token), CancellationToken.None);
        }
    }

    private bool IsWanted(int slot)
    {
        lock (gate) return slot < wanted;
    }

    private async Task WorkAsync(int slot, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested && IsWanted(slot))
        {
            var outcome = await RunOnceAsync(cancellationToken);
            if (outcome is Ok<bool, StoreError> { Value: true }) continue;

            if (outcome is Fail<bool, StoreError> fail) EngineLog.QueueUnavailable(logger, fail.Error.Value, ErrorInfo.CodeOf(fail.Error.Value));

            await Task.Delay(options.Value.PollInterval, timeProvider, cancellationToken);
        }
    }

    private async Task<Result<bool, StoreError>> ExecuteUnlessHeldAsync(Operation operation, CancellationToken cancellationToken)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        while (true)
        {
            Task? resume;
            lock (gate)
            {
                if (held.Contains(operation.SyncJobId)) return new Ok<bool, StoreError>(true);
                if (pausedAll) resume = Task.Delay(options.Value.PollInterval, timeProvider, cancellationToken);
                else if (paused.TryGetValue(operation.SyncJobId, out var state)) resume = state.Resumed.Task;
                else
                {
                    executing[operation.Id] = (operation.SyncJobId, done);
                    break;
                }
            }

            await resume.WaitAsync(cancellationToken);
        }

        try
        {
            return await ExecuteAsync(operation, cancellationToken);
        }
        finally
        {
            lock (gate) executing.Remove(operation.Id);
            done.SetResult();
        }
    }

    private async Task<Result<bool, StoreError>> ExecuteAsync(Operation operation, CancellationToken cancellationToken)
    {
        using var span = WorkflowTelemetry.StartExecute(operation);
        using var scope = CorrelationScope.Begin(logger, operation.Id.Value.ToString(), operation.ItemId.Value.ToString(), operation.SyncJobId.Value.ToString());
        OperationLog.Started(logger, operation.Type.ToString(), operation.Attempts);
        var started = timeProvider.GetTimestamp();
        metrics.RecordStarted(operation, timeProvider.GetUtcNow());
        var result = await executor.ExecuteAsync(operation, cancellationToken);
        metrics.RecordDuration(timeProvider.GetElapsedTime(started));
        RecordOutcome(operation, result);
        if (result is Fail<Unit, ProviderError> failed) WorkflowTelemetry.Fail(span, failed.Error.Value?.GetType().Name ?? "unknown", failed.Error.Value?.ToString() ?? string.Empty);

        return await SettleOperationAsync(operation, result, cancellationToken);
    }

    private async Task<Result<bool, StoreError>> SettleOperationAsync(Operation operation, Result<Unit, ProviderError> result, CancellationToken cancellationToken)
    {
        var settled = result switch
        {
            Ok<Unit, ProviderError> => await CompleteAsync(operation, cancellationToken),
            Fail<Unit, ProviderError> fail => await FailAsync(operation, fail.Error, cancellationToken),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

        return settled switch
        {
            Ok<Unit, StoreError> => new Ok<bool, StoreError>(true),
            Fail<Unit, StoreError> fail => new Fail<bool, StoreError>(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    private void RecordOutcome(Operation operation, Result<Unit, ProviderError> result)
    {
        if (result is Fail<Unit, ProviderError> fail)
        {
            metrics.RecordFailed(operation.Type, fail.Error.Value?.GetType().Name ?? "unknown");
            return;
        }

        metrics.RecordCompleted(operation.Type);
        SyncMetrics.Shared.ItemsSynchronised(operation.Type);
    }

    private async Task<Result<Unit, StoreError>> FailAsync(Operation operation, ProviderError error, CancellationToken cancellationToken)
    {
        var retryAt = RetryDelay(operation, error).Map(delay => timeProvider.GetUtcNow() + delay);
        LogFailure(operation, error, retryAt);

        var failed = (error.Value, retryAt) is (RateLimited, Option<DateTimeOffset>.Some at)
            ? await store.ThrottleAsync(operation.Id, $"{error.Value}", at.Value, cancellationToken)
            : await store.FailAsync(operation.Id, $"{error.Value}", retryAt.ToNullable(), cancellationToken);
        if (failed is Ok<Unit, StoreError> && retryAt is Option<DateTimeOffset>.Some) metrics.RecordRetry(operation.Type, error.Value?.GetType().Name ?? "unknown");

        return failed;
    }

    private async Task<Result<Unit, StoreError>> CompleteAsync(Operation operation, CancellationToken cancellationToken)
    {
        var completed = await store.CompleteAsync(operation.Id, cancellationToken);
        if (completed is Ok<Unit, StoreError>) OperationLog.Completed(logger, operation.Type.ToString(), operation.Attempts);

        return completed;
    }

    private void LogFailure(Operation operation, ProviderError error, Option<DateTimeOffset> retryAt)
    {
        var reason = $"{error.Value}";
        var code = ErrorInfo.CodeOf(error.Value);
        switch (error.Value, retryAt)
        {
            case (RateLimited, Option<DateTimeOffset>.Some at):
                OperationLog.RateLimitEncountered(logger, operation.Attempts, at.Value, code);
                break;
            case (_, Option<DateTimeOffset>.Some at):
                OperationLog.RetryScheduled(logger, operation.Attempts, at.Value, reason, code);
                break;
            case (AuthenticationFailed, Option<DateTimeOffset>.None):
                OperationLog.AuthenticationExpired(logger, operation.Attempts, reason, code);
                break;
            default:
                OperationLog.Failed(logger, operation.Attempts, reason, code);
                break;
        }
    }

    private Option<TimeSpan> RetryDelay(Operation operation, ProviderError error)
        => error switch
        {
            RateLimited limited => Option.Some(limited.RetryAfter),
            Transient => IsOutOfAttempts(operation) ? Option.None<TimeSpan>() : Option.Some(options.Value.RetryBaseDelay * Math.Pow(2, operation.Attempts - 1)),
            AuthenticationFailed => Option.None<TimeSpan>(),
            Permanent => Option.None<TimeSpan>(),
            InvalidDeltaToken => Option.None<TimeSpan>()
        };

    private bool IsOutOfAttempts(Operation operation) => operation.Attempts >= Math.Max(1, options.Value.MaxAttempts);

    private sealed class PauseState
    {
        public TaskCompletionSource Resumed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
