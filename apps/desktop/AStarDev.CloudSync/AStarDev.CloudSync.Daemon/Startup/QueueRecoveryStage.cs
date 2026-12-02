using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.Daemon.Startup;

/// <summary>Stage 4: operations left running by a daemon that stopped mid-operation are marked with the reason and put back in the queue to run again.</summary>
internal sealed class QueueRecoveryStage(IOperationStore operations, IDatabaseState databaseState, StartupProgress progress, ILogger<QueueRecoveryStage> logger) : IStartupStage
{
    /// <inheritdoc/>
    public string Name => ApplicationConstants.QueueRecoveryStageName;

    /// <inheritdoc/>
    /// <remarks>A database in recovery mode is skipped, because its queue cannot be trusted. Dead-lettered operations are left as they are. A queue that cannot be written is a <see cref="StartupError"/>.</remarks>
    public async Task<Result<Unit, StartupError>> ExecuteAsync(CancellationToken cancellationToken)
    {
        if (databaseState.Mode == DatabaseMode.Recovery) return new Ok<Unit, StartupError>(Unit.Instance);

        await progress.ReportAsync(StartupStep.RecoveringOperations, cancellationToken);
        var requeued = await operations.RequeueRunningAsync(ApplicationConstants.InterruptedOperationReason, cancellationToken);

        return requeued switch
        {
            Ok<int, StoreError> ok => Log(ok.Value),
            Fail<int, StoreError> fail => new Fail<Unit, StartupError>(new StartupError(Name, StoreErrorMessages.Describe(fail.Error, "requeued", "interrupted operations"))),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    private Result<Unit, StartupError> Log(int requeued)
    {
        if (requeued > 0) StartupLog.OperationsRequeued(logger, requeued);

        return new Ok<Unit, StartupError>(Unit.Instance);
    }
}
