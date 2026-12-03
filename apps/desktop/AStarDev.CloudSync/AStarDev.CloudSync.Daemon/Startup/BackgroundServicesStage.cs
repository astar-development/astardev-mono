using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Errors;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.Daemon.Startup;

/// <summary>Stage 5: start the background work. Today that is the crawl of every enabled job, which continues from its checkpoints, and the observation of its local root; the operation scheduler, workers and delta processing arrive in later slices.</summary>
internal sealed class BackgroundServicesStage(ISyncJobStore jobs, SyncRunner runner, LocalObservationRunner observation, OperationScheduler scheduler, ConflictResolver conflictResolver, ISyncPauseStore pause, IDatabaseState databaseState, StartupProgress progress, ILogger<BackgroundServicesStage> logger) : IStartupStage
{
    /// <inheritdoc/>
    public string Name => ApplicationConstants.BackgroundServicesStageName;

    /// <inheritdoc/>
    /// <remarks>
    /// Returns without waiting for any crawl. A database in recovery mode is skipped, because its jobs cannot be trusted. A job that cannot be started is logged and the others still start;
    /// jobs that cannot be listed are a <see cref="StartupError"/>, as is a pause that cannot be read, so a paused daemon never starts syncing by mistake. A saved pause is applied before anything starts.
    /// </remarks>
    public async Task<Result<Unit, StartupError>> ExecuteAsync(CancellationToken cancellationToken)
    {
        if (databaseState.Mode == DatabaseMode.Recovery) return new Ok<Unit, StartupError>(Unit.Instance);

        switch (await pause.IsPausedAsync(cancellationToken))
        {
            case Fail<bool, StoreError> pauseFail:
                return new Fail<Unit, StartupError>(new StartupError(Name, StoreErrorMessages.Describe(pauseFail.Error, "read", "pause")));
            case Ok<bool, StoreError> { Value: true }:
                scheduler.Pause();
                await runner.PauseAsync(cancellationToken);
                break;
        }

        scheduler.Start();
        await progress.ReportAsync(StartupStep.CountingConflicts, cancellationToken);
        if (await conflictResolver.RefreshOpenConflictCountAsync(cancellationToken) is Fail<Unit, StoreError> countFail) StartupLog.ConflictCountUnreadable(logger, StoreErrorMessages.Describe(countFail.Error, "count", "conflict"), ErrorInfo.CodeOf(countFail.Error.Value));

        return await jobs.ListAsync(cancellationToken) switch
        {
            Ok<IReadOnlyList<SyncJob>, StoreError> listed => await ResumeAllAsync(listed.Value, cancellationToken),
            Fail<IReadOnlyList<SyncJob>, StoreError> fail => new Fail<Unit, StartupError>(new StartupError(Name, StoreErrorMessages.Describe(fail.Error, "read", "sync job"))),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    private async Task<Result<Unit, StartupError>> ResumeAllAsync(IReadOnlyList<SyncJob> listed, CancellationToken cancellationToken)
    {
        foreach (var job in listed.Where(job => job.Enabled))
        {
            await progress.ReportAsync(StartupStep.ResumingSync, job.Name, cancellationToken);
            if (await runner.StartAsync(job.Id, cancellationToken) is Fail<Unit, StoreError> fail) StartupLog.JobResumeFailed(logger, job.Id.Value, StoreErrorMessages.Describe(fail.Error, "read", "sync job"), ErrorInfo.CodeOf(fail.Error.Value));
            if (await observation.StartAsync(job.Id, cancellationToken) is Fail<Unit, StoreError> observationFail) StartupLog.JobObservationFailed(logger, job.Id.Value, StoreErrorMessages.Describe(observationFail.Error, "read", "sync job"), ErrorInfo.CodeOf(observationFail.Error.Value));
        }

        return new Ok<Unit, StartupError>(Unit.Instance);
    }
}
