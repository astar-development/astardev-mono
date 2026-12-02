using System.Diagnostics;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.SyncEngine;

/// <summary>Commits a staged baseline only after an in-scope operation succeeds; a stale out-of-scope operation discards its staged baseline without running.</summary>
internal sealed class KnownSnapshotCommitter(IOperationExecutor inner, IKnownSnapshotStore knownStore, IStagedKnownSnapshotStore stagedSnapshots, ISyncScopeStore scopes, IItemStateStore itemStore) : IOperationExecutor
{
    /// <inheritdoc/>
    /// <remarks>A failed run commits nothing. When the work succeeded but the commit could not be stored the result is a <see cref="Transient"/> failure, so the operation runs again; operations are idempotent.</remarks>
    public async Task<Result<Unit, ProviderError>> ExecuteAsync(Operation operation, CancellationToken cancellationToken)
    {
        switch (await InScopeAsync(operation, cancellationToken))
        {
            case Ok<bool, ProviderError> { Value: false }:
                return await DiscardAsync(operation, cancellationToken);
            case Ok<bool, ProviderError> { Value: true }:
                break;
            case Fail<bool, ProviderError> fail:
                return new Fail<Unit, ProviderError>(fail.Error);
            default:
                throw new InvalidOperationException("Unexpected result type.");
        }

        var result = await inner.ExecuteAsync(operation, cancellationToken);
        if (result is Fail<Unit, ProviderError>) return result;

        using var span = WorkflowTelemetry.StartCommit(operation);

        return await knownStore.CommitAsync(operation.Id, cancellationToken) switch
        {
            Ok<Unit, StoreError> => result,
            Fail<Unit, StoreError> fail => CommitFailed(span, operation, fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    private static Fail<Unit, ProviderError> CommitFailed(Activity? span, Operation operation, StoreError error)
    {
        WorkflowTelemetry.Fail(span, error.Value?.GetType().Name ?? "unknown", "The baseline could not be stored.");

        return new Fail<Unit, ProviderError>(new Transient($"The baseline of operation {operation.Id.Value} could not be stored: {error.Value}"));
    }

    private async Task<Result<bool, ProviderError>> InScopeAsync(Operation operation, CancellationToken cancellationToken)
        => await scopes.ListAsync(operation.SyncJobId, cancellationToken) switch
        {
            Ok<IReadOnlyList<SyncScope>, StoreError> selected => await ItemNeighbourhood.ReadAsync(itemStore, knownStore, operation.SyncJobId, operation.ItemId, cancellationToken) switch
            {
                Ok<ItemRows, StoreError> rows => IsCovered(rows.Value, operation.ItemId, selected.Value),
                Fail<ItemRows, StoreError> fail => Unreadable(fail.Error),
                _ => throw new InvalidOperationException("Unexpected result type.")
            },
            Fail<IReadOnlyList<SyncScope>, StoreError> fail => Unreadable(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    private static Result<bool, ProviderError> IsCovered(ItemRows rows, ItemId itemId, IReadOnlyList<SyncScope> scopes)
    {
        var state = CanonicalStateBuilder.Build(rows.Items, rows.Known).FirstOrDefault(candidate => candidate.ItemId == itemId);
        var path = state?.Remote?.Path ?? state?.Local?.Path ?? state?.Known?.Path;

        return path is { } currentPath ? new Ok<bool, ProviderError>(ScopeCoverage.Covers(scopes, currentPath)) : new Ok<bool, ProviderError>(true);
    }

    private static Fail<bool, ProviderError> Unreadable(StoreError error) => new(new Transient($"The state of the operation could not be read: {error.Value}"));

    private async Task<Result<Unit, ProviderError>> DiscardAsync(Operation operation, CancellationToken cancellationToken)
        => await stagedSnapshots.DiscardAsync(operation.Id, cancellationToken) switch
        {
            Ok<Unit, StoreError> => new Ok<Unit, ProviderError>(Unit.Instance),
            Fail<Unit, StoreError> fail => new Fail<Unit, ProviderError>(new Transient($"The staged baseline of operation {operation.Id.Value} could not be discarded: {fail.Error.Value}")),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
}
