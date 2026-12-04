using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Errors;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Answers <see cref="ResumeSync"/> by clearing the pause in the <see cref="ISyncPauseStore"/>, letting the <see cref="OperationScheduler"/> start operations again and asking the <see cref="SyncRunner"/> to crawl every enabled job.</summary>
internal sealed class ResumeSyncHandler(ISyncPauseStore store, ISyncJobStore jobs, SyncRunner runner, OperationScheduler scheduler, AuditJournal audit, IIpcServer server, SyncPauseGate gate, ILogger<ResumeSyncHandler> logger)
{
    /// <summary>Resumes all syncing and answers without waiting for any crawl.</summary>
    /// <returns>
    /// <see cref="CommandOutcome.Accepted"/> once resumed, also when nothing was paused. <see cref="CommandOutcome.Rejected"/> with a message for the user, and still paused, when the jobs cannot be listed or the pause cannot be cleared;
    /// also rejected, but resumed, when a job cannot be started again. Cancellation propagates as <see cref="OperationCanceledException"/>.
    /// </returns>
    public async Task<Result<CommandResult, IpcError>> HandleAsync(ResumeSync command, CancellationToken cancellationToken)
    {
        await gate.Changing.WaitAsync(cancellationToken);
        try
        {
            return await ResumeAsync(cancellationToken);
        }
        finally
        {
            gate.Changing.Release();
        }
    }

    private async Task<Result<CommandResult, IpcError>> ResumeAsync(CancellationToken cancellationToken)
    {
        if (!scheduler.IsPaused) return Accept();

        // Listed before anything changes, so a failure leaves the daemon wholly paused.
        return await jobs.ListAsync(cancellationToken) switch
        {
            Ok<IReadOnlyList<SyncJob>, StoreError> listed => await ClearAsync(listed.Value, cancellationToken),
            Fail<IReadOnlyList<SyncJob>, StoreError> fail => Reject(StoreErrorMessages.Describe(fail.Error, "read", "sync job"), ErrorInfo.CodeOf(fail.Error.Value)),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    private async Task<Result<CommandResult, IpcError>> ClearAsync(IReadOnlyList<SyncJob> listed, CancellationToken cancellationToken)
        => await store.ResumeAsync(cancellationToken) switch
        {
            Ok<Unit, StoreError> => await ApplyAsync(listed),
            Fail<Unit, StoreError> fail => Reject(StoreErrorMessages.Describe(fail.Error, "saved", "resume"), ErrorInfo.CodeOf(fail.Error.Value)),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    // Not cancellable: the pause is already cleared, so stopping part way would leave jobs idle until a restart.
    private async Task<Result<CommandResult, IpcError>> ApplyAsync(IReadOnlyList<SyncJob> listed)
    {
        await runner.ResumeAsync(CancellationToken.None);
        scheduler.Resume();
        var failure = Option.None<StoreError>();
        foreach (var job in listed.Where(job => job.Enabled))
        {
            if (await runner.StartAsync(job.Id, CancellationToken.None) is Fail<Unit, StoreError> fail) failure = Option.Some(fail.Error);
        }

        DaemonLog.SyncResumed(logger);
        await audit.RecordAsync(nameof(SyncResumed), Guid.Empty, new { paused = false }, CancellationToken.None);
        if (await server.PublishAsync(new SyncResumed(), CancellationToken.None) is Fail<Unit, IpcError> unpublished) DaemonLog.PublishFailed(logger, nameof(SyncResumed), unpublished.Error.Value, ErrorInfo.CodeOf(unpublished.Error.Value));

        return failure is Option<StoreError>.Some some ? Reject(StoreErrorMessages.Describe(some.Value, "read", "sync job"), ErrorInfo.CodeOf(some.Value.Value)) : Accept();
    }

    private static Ok<CommandResult, IpcError> Accept() => new(new CommandResult(CommandOutcome.Accepted));

    private Ok<CommandResult, IpcError> Reject(string message, ErrorCode errorCode)
    {
        DaemonLog.ResumeSyncFailed(logger, message, errorCode);

        return new Ok<CommandResult, IpcError>(new CommandResult(CommandOutcome.Rejected, message));
    }
}
