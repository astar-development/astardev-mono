using AStarDev.CloudSync.Errors;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Answers <see cref="PauseSync"/> by saving the pause in the <see cref="ISyncPauseStore"/>, then stopping the <see cref="OperationScheduler"/> from starting operations and the <see cref="SyncRunner"/> from crawling.</summary>
internal sealed class PauseSyncHandler(ISyncPauseStore store, SyncRunner runner, OperationScheduler scheduler, AuditJournal audit, IIpcServer server, SyncPauseGate gate, ILogger<PauseSyncHandler> logger)
{
    /// <summary>Pauses all syncing and answers once every crawl has ended, without waiting for running operations, which finish on their own.</summary>
    /// <returns>
    /// <see cref="CommandOutcome.Accepted"/> once paused, also when already paused, or <see cref="CommandOutcome.Rejected"/> with a message for the user, and nothing paused, when the pause cannot be saved.
    /// Cancellation propagates as <see cref="OperationCanceledException"/>.
    /// </returns>
    public async Task<Result<CommandResult, IpcError>> HandleAsync(PauseSync command, CancellationToken cancellationToken)
    {
        await gate.Changing.WaitAsync(cancellationToken);
        try
        {
            return await PauseAsync(cancellationToken);
        }
        finally
        {
            gate.Changing.Release();
        }
    }

    private async Task<Result<CommandResult, IpcError>> PauseAsync(CancellationToken cancellationToken)
    {
        if (scheduler.IsPaused) return Accept();

        return await store.PauseAsync(cancellationToken) switch
        {
            Ok<Unit, StoreError> => await ApplyAsync(cancellationToken),
            Fail<Unit, StoreError> fail => Reject(StoreErrorMessages.Describe(fail.Error, "saved", "pause"), ErrorInfo.CodeOf(fail.Error.Value)),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    private async Task<Result<CommandResult, IpcError>> ApplyAsync(CancellationToken cancellationToken)
    {
        scheduler.Pause();
        await runner.PauseAsync(cancellationToken);
        DaemonLog.SyncPaused(logger);
        await audit.RecordAsync(nameof(SyncPaused), Guid.Empty, new { paused = true }, cancellationToken);
        if (await server.PublishAsync(new SyncPaused(), cancellationToken) is Fail<Unit, IpcError> fail) DaemonLog.PublishFailed(logger, nameof(SyncPaused), fail.Error.Value, ErrorInfo.CodeOf(fail.Error.Value));

        return Accept();
    }

    private static Ok<CommandResult, IpcError> Accept() => new(new CommandResult(CommandOutcome.Accepted));

    private Ok<CommandResult, IpcError> Reject(string message, ErrorCode errorCode)
    {
        DaemonLog.PauseSyncFailed(logger, message, errorCode);

        return new Ok<CommandResult, IpcError>(new CommandResult(CommandOutcome.Rejected, message));
    }
}
