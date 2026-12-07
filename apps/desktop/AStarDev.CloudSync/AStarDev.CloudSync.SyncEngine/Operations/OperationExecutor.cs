using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.SyncEngine;

/// <summary>
/// Carries out one claimed operation against the provider or the local disk. It only does the work the reconciler already decided on: it reads the item through the stores,
/// never replaces or deletes content the operation does not name, and writes no sync state except the staged baseline of a transfer and, through <see cref="LocalObserver"/>, what a download left on disk. Baselines are committed by <see cref="KnownSnapshotCommitter"/> after success.
/// </summary>
internal sealed class OperationExecutor(ISyncJobStore jobStore, IJobAccounts jobAccounts, IItemStateStore itemStore, IKnownSnapshotStore knownStore, ICloudProvider provider, ILocalFileStore files, LocalObserver observer) : IOperationExecutor
{
    /// <inheritdoc/>
    /// <remarks>
    /// Rebuilds the item's canonical state, as the planner saw it, from only the rows that can change it (see <see cref="ItemNeighbourhood"/>), and acts on it. A store that cannot be read is <see cref="Transient"/>.
    /// A local file that is locked, access-denied or outside the root is <see cref="Permanent"/>, so the operation dead-letters at once.
    /// A download, upload or rename whose item has vanished is <see cref="Permanent"/>; a delete whose item has vanished is success, so every operation is safe to repeat.
    /// A finished upload or download stages the snapshot it actually transferred as the baseline, replacing the one planned, because the file may have changed since planning; a staging failure is <see cref="Transient"/>.
    /// An upload's baseline takes the size and modified time the provider reports for the stored item, so the next delta that reports the item unchanged plans nothing.
    /// A finished download also records the downloaded file as seen on disk, with the hash taken while it was written, so no scan reads it again; a file changed since is read, and failing to record does not fail the operation.
    /// A local delete is refused as <see cref="Permanent"/>, keeping the file, when its content on disk no longer matches the baseline, or, for a delete the user chose in a conflict, the last local observation.
    /// A remote delete is refused as <see cref="Permanent"/>, so it dead-letters for the user to decide, when the file is on disk at its remote, baseline or local path: nothing is deleted from the provider while a local copy exists.
    /// </remarks>
    public async Task<Result<Unit, ProviderError>> ExecuteAsync(Operation operation, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return await jobStore.GetAsync(operation.SyncJobId, cancellationToken).ConfigureAwait(false) switch
        {
            Ok<SyncJob, StoreError> job => await FindAccountAsync(operation, job.Value, cancellationToken).ConfigureAwait(false),
            Fail<SyncJob, StoreError> fail => Unreadable(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    private async Task<Result<Unit, ProviderError>> FindAccountAsync(Operation operation, SyncJob job, CancellationToken cancellationToken)
        => await jobAccounts.AccountIdentifierAsync(operation.SyncJobId, cancellationToken).ConfigureAwait(false) switch
        {
            Ok<string, StoreError> account => await ReadItemsAsync(operation, new JobTarget(job, account.Value), cancellationToken).ConfigureAwait(false),
            Fail<string, StoreError> fail => Unreadable(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    private static Fail<Unit, ProviderError> Unreadable(StoreError error) => new(new Transient($"The state of the operation could not be read: {error.Value}"));

    private static Fail<Unit, ProviderError> Missing(string what) => new(new Permanent($"The operation's {what} is no longer known."));

    private static Result<Unit, ProviderError> Done() => new Ok<Unit, ProviderError>(Unit.Instance);

    private async Task<Result<Unit, ProviderError>> ReadItemsAsync(Operation operation, JobTarget target, CancellationToken cancellationToken)
        => await ItemNeighbourhood.ReadAsync(itemStore, knownStore, operation.SyncJobId, operation.ItemId, cancellationToken).ConfigureAwait(false) switch
        {
            Ok<ItemRows, StoreError> rows => await RunAsync(operation, target, CanonicalStateBuilder.Build(rows.Value.Items, rows.Value.Known).FirstOrDefault(state => state.ItemId == operation.ItemId), cancellationToken).ConfigureAwait(false),
            Fail<ItemRows, StoreError> fail => Unreadable(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    private async Task<Result<Unit, ProviderError>> RunAsync(Operation operation, JobTarget target, CanonicalItemState? state, CancellationToken cancellationToken)
    {
        using var span = operation.Type is OperationType.DownloadFile or OperationType.UploadFile or OperationType.RenameRemote or OperationType.DeleteRemote ? WorkflowTelemetry.StartProviderRequest(operation) : null;
        var outcome = await DispatchAsync(operation, target, state, cancellationToken).ConfigureAwait(false);
        if (outcome is Fail<Unit, ProviderError> fail) WorkflowTelemetry.Fail(span, fail.Error.Value?.GetType().Name ?? "unknown", fail.Error.Value?.ToString() ?? string.Empty);

        return outcome;
    }

    private Task<Result<Unit, ProviderError>> DispatchAsync(Operation operation, JobTarget target, CanonicalItemState? state, CancellationToken cancellationToken)
    {
        var type = operation.Type;
        if (type == OperationType.DownloadFile) return DownloadAsync(operation, target, state, cancellationToken);
        if (type == OperationType.UploadFile) return UploadAsync(operation, target, state, cancellationToken);
        if (type == OperationType.RenameRemote) return RenameRemoteAsync(target.AccountIdentifier, state, cancellationToken);
        if (type == OperationType.RenameLocal) return Task.FromResult(RenameLocal(target.Root, state));
        if (type == OperationType.DeleteRemote) return DeleteRemoteAsync(target, state, cancellationToken);

        return DeleteLocalAsync(operation, target.Root, state, cancellationToken);
    }

    private async Task<Result<Unit, ProviderError>> DownloadAsync(Operation operation, JobTarget target, CanonicalItemState? state, CancellationToken cancellationToken)
    {
        if (state?.Remote is not { } remote) return Missing("remote item");

        var path = state.Local?.Path ?? remote.Path;

        return await provider.DownloadAsync(target.AccountIdentifier, remote.ItemId, cancellationToken).ConfigureAwait(false) switch
        {
            Ok<Stream, ProviderError> content => await SaveAsync(target.Root, path, content.Value, remote.ModifiedUtc, cancellationToken)
                .BindAsync(written => RestageAsync(operation, Downloaded(path, remote), cancellationToken)
                    .BindAsync(_ => ObservedAsync(target.Job, written, cancellationToken))).ConfigureAwait(false),
            Fail<Stream, ProviderError> fail => new Fail<Unit, ProviderError>(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    private static KnownSnapshot Downloaded(RelativePath path, RemoteSnapshot remote) => new(path, remote.Size, remote.ModifiedUtc, remote.ETag.Value.Length > 0 ? remote.ETag : null, remote.Fingerprint);

    private static KnownSnapshot Uploaded(RelativePath path, LocalSnapshot local) => new(path, local.Size, local.ModifiedUtc, null, local.Fingerprint);

    // The provider keeps its own size and modified time for what it stored, and the next delta compares against those; the local side is compared by fingerprint.
    private static KnownSnapshot Uploaded(RelativePath path, LocalSnapshot local, ProviderItem stored) => new(path, stored.Size, stored.ModifiedUtc, null, local.Fingerprint);

    private async Task<Result<Unit, ProviderError>> RestageAsync(Operation operation, KnownSnapshot transferred, CancellationToken cancellationToken)
        => await knownStore.StageAsync(operation.SyncJobId, operation.Id, operation.ItemId, transferred, cancellationToken).ConfigureAwait(false) switch
        {
            Ok<Unit, StoreError> => new Ok<Unit, ProviderError>(Unit.Instance),
            Fail<Unit, StoreError> fail => new Fail<Unit, ProviderError>(new Transient($"The baseline of operation {operation.Id.Value} could not be staged: {fail.Error.Value}")),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    private async Task<Result<Unit, ProviderError>> ObservedAsync(SyncJob job, LocalSnapshot written, CancellationToken cancellationToken)
    {
        await observer.RecordDownloadAsync(job, written, cancellationToken).ConfigureAwait(false);

        return Done();
    }

    private async Task<Result<LocalSnapshot, ProviderError>> SaveAsync(string root, RelativePath target, Stream content, DateTimeOffset modifiedUtc, CancellationToken cancellationToken)
    {
        await using (content.ConfigureAwait(false)) return await files.WriteAsync(root, target, content, modifiedUtc, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<Unit, ProviderError>> UploadAsync(Operation operation, JobTarget target, CanonicalItemState? state, CancellationToken cancellationToken)
    {
        if (state?.Local is not { } local) return Missing("local file");

        var source = files.Exists(target.Root, local.Path) || state.Remote is null ? local.Path : state.Remote.Path;
        var request = state.Remote?.Path ?? local.Path;

        return files.OpenRead(target.Root, source) switch
        {
            Ok<Stream, ProviderError> content => await SendAsync(target.AccountIdentifier, new UploadRequest(request, content.Value, local.ModifiedUtc), cancellationToken)
                .BindAsync(stored => RestageAsync(operation, Uploaded(request, local, stored), cancellationToken)).ConfigureAwait(false),
            Fail<Stream, ProviderError> fail => new Fail<Unit, ProviderError>(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    private async Task<Result<ProviderItem, ProviderError>> SendAsync(string accountIdentifier, UploadRequest request, CancellationToken cancellationToken)
    {
        await using (request.Content.ConfigureAwait(false)) return await provider.UploadAsync(accountIdentifier, request, cancellationToken).ConfigureAwait(false);
    }

    private Task<Result<Unit, ProviderError>> RenameRemoteAsync(string accountIdentifier, CanonicalItemState? state, CancellationToken cancellationToken)
        => state is { Remote: { } remote, Local: { } local }
            ? provider.RenameAsync(accountIdentifier, remote.ItemId, local.Path, cancellationToken)
            : Task.FromResult<Result<Unit, ProviderError>>(Missing("local or remote item"));

    private Result<Unit, ProviderError> RenameLocal(string root, CanonicalItemState? state)
        => state is { Remote: { } remote, Local: { } local }
            ? files.Move(root, local.Path, remote.Path)
            : Missing("local or remote item");

    private Task<Result<Unit, ProviderError>> DeleteRemoteAsync(JobTarget target, CanonicalItemState? state, CancellationToken cancellationToken)
        => state is { Remote: { } remote } ? DeleteUnlessOnDiskAsync(target, state, remote, cancellationToken) : Task.FromResult(Done());

    private Task<Result<Unit, ProviderError>> DeleteUnlessOnDiskAsync(JobTarget target, CanonicalItemState state, RemoteSnapshot remote, CancellationToken cancellationToken)
        => IsOnDisk(target.Root, state, remote)
            ? Task.FromResult<Result<Unit, ProviderError>>(new Fail<Unit, ProviderError>(new Permanent("The remote item was not deleted because the file still exists on disk.")))
            : provider.DeleteAsync(target.AccountIdentifier, remote.ItemId, cancellationToken);

    private bool IsOnDisk(string root, CanonicalItemState state, RemoteSnapshot remote)
        => files.Exists(root, remote.Path) || (state.Known is { } known && files.Exists(root, known.Path)) || (state.Local is { } local && files.Exists(root, local.Path));

    private Task<Result<Unit, ProviderError>> DeleteLocalAsync(Operation operation, string root, CanonicalItemState? state, CancellationToken cancellationToken)
    {
        if (state?.Local is not { } local) return Task.FromResult(Done());

        // A planned delete may only remove what was last synchronised; the user's own resolution may remove the changed file they were shown.
        var expected = operation.Priority == OperationPriority.UserInitiated ? Uploaded(local.Path, local) : state.Known;

        return expected is null
            ? Task.FromResult<Result<Unit, ProviderError>>(Missing("baseline"))
            : files.DeleteAsync(root, local.Path, expected, cancellationToken);
    }
}
