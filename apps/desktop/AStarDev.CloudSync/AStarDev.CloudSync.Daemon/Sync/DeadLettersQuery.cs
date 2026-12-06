using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Answers <see cref="GetDeadLetters"/> from the <see cref="IOperationStore"/>, the item state and the accounts.</summary>
internal sealed class DeadLettersQuery(IOperationStore store, OperationLookup lookup)
{
    /// <summary>Reads the requested page of the operations that gave up after their retries, so one answer fits an IPC frame.</summary>
    /// <returns>The page with how many operations gave up in all, empty when there are none; a negative <see cref="GetDeadLetters.Skip"/> counts as zero and a <see cref="GetDeadLetters.Take"/> outside 1 to <see cref="ApplicationConstants.ListLimit"/> is brought into that range. An operation whose
    /// item the daemon no longer knows keeps an empty path, and one whose job or account it cannot find keeps an empty account name. <see cref="HandlerFailed"/> with a message for the user when the store fails. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public async Task<Result<DeadLettersView, IpcError>> HandleAsync(GetDeadLetters query, CancellationToken cancellationToken)
        => await store.ListDeadLettersAsync(Paging.Skip(query.Skip), Paging.Take(query.Take), cancellationToken)
            .BindAsync(page => lookup.ItemsAsync(page.Items, cancellationToken)
                .BindAsync(stateOf => lookup.AccountNamesAsync(cancellationToken)
                    .BindAsync(accountOf => Task.FromResult(Result.Success<DeadLettersView, StoreError>(new DeadLettersView(page.Total,
                        [.. page.Items.Select(operation => ViewOf(operation, stateOf.GetValueOrDefault(operation.ItemId), accountOf.GetValueOrDefault(operation.SyncJobId, string.Empty)))]))))))
            .MapErrorAsync(error => (IpcError)new HandlerFailed(StoreErrorMessages.Describe(error, "read", "dead-lettered operations")));

    private static DeadLetterView ViewOf(Operation operation, CanonicalItemState? state, string accountName)
        => new(operation.Id.Value, operation.ItemId.Value, OperationLookup.PathOf(state), operation.Type.ToString(), operation.Attempts, operation.LastError, operation.CreatedUtc, accountName);
}
