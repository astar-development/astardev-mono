using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Answers <see cref="ResolveAllDeadLetters"/> by requeueing or dropping every dead-lettered operation at once.</summary>
internal sealed class ResolveAllDeadLettersHandler(IOperationStore store, SyncStatusQuery status, QueueQuery queue)
{
    /// <summary>Applies the resolution to all the dead letters, only when there are as many as the command expects.</summary>
    /// <returns>
    /// <see cref="CommandOutcome.Accepted"/> once every one is resolved, <see cref="CommandOutcome.Rejected"/> with a message for the user when the number differs or the store fails,
    /// or <see cref="CommandOutcome.ValidationError"/> for an unknown resolution. Cancellation propagates as <see cref="OperationCanceledException"/>.
    /// </returns>
    public async Task<Result<CommandResult, IpcError>> HandleAsync(ResolveAllDeadLetters command, CancellationToken cancellationToken)
        => command.Resolution switch
        {
            DeadLetterResolution.Retry => await AnswerAsync(await store.RequeueAllDeadLettersAsync(command.ExpectedTotal, cancellationToken), "requeued", cancellationToken),
            DeadLetterResolution.Ignore => await AnswerAsync(await store.DiscardAllDeadLettersAsync(command.ExpectedTotal, cancellationToken), "dropped", cancellationToken),
            _ => new Ok<CommandResult, IpcError>(new CommandResult(CommandOutcome.ValidationError, "That resolution is not supported."))
        };

    private async Task<Result<CommandResult, IpcError>> AnswerAsync(Result<Unit, StoreError> result, string failedAction, CancellationToken cancellationToken)
    {
        if (result is Fail<Unit, StoreError> fail) return new Ok<CommandResult, IpcError>(new CommandResult(CommandOutcome.Rejected, StoreErrorMessages.Describe(fail.Error, failedAction, "operations")));

        _ = await status.PublishIfChangedAsync(cancellationToken);
        _ = await queue.PublishIfChangedAsync(cancellationToken);

        return new Ok<CommandResult, IpcError>(new CommandResult(CommandOutcome.Accepted));
    }
}
