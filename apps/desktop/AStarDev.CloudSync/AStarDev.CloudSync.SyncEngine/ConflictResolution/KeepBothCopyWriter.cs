using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.SyncEngine;

/// <summary>Writes the local copy that keep both makes before the remote file replaces the original.</summary>
/// <param name="files">Reads the original and writes the copy.</param>
/// <param name="observations">Records the copy as a new local item.</param>
/// <param name="timeProvider">Stamps the copy's name and its observation.</param>
internal sealed class KeepBothCopyWriter(ILocalFileStore files, ILocalObservationStore observations, TimeProvider timeProvider)
{
    /// <summary>Copies the local file to <c>&lt;name&gt; (Conflict - yyyy-MM-dd HHmmss)&lt;ext&gt;</c>, with a numeric suffix on a clash, and records the copy.</summary>
    /// <param name="conflict">The conflict being resolved.</param>
    /// <param name="job">The job of the conflict, whose local root holds the file.</param>
    /// <param name="local">The local file to copy.</param>
    /// <param name="items">The job's file rows, whose paths the copy must not take.</param>
    /// <param name="cancellationToken">Cancelling abandons the copy and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>The path of the copy, <see cref="KeepBothCopyFailed"/> when it cannot be read or written, or <see cref="ResolutionStoreFailed"/> when it cannot be recorded.</returns>
    public async Task<Result<RelativePath, ResolutionError>> CopyAsync(Conflict conflict, SyncJob job, LocalSnapshot local, IReadOnlyList<StoredItem> items, CancellationToken cancellationToken)
    {
        var root = job.LocalRootPath;
        var taken = items.Select(item => item.Path).ToHashSet();
        var target = KeepBoth.NameCopy(local.Path, timeProvider.GetUtcNow(), path => taken.Contains(path) || files.Exists(root, path));

        return files.OpenRead(root, local.Path) switch
        {
            Ok<Stream, ProviderError> content => await WriteAsync(conflict, job, local, target, content.Value, cancellationToken),
            Fail<Stream, ProviderError> fail => Refused(conflict, fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    private async Task<Result<RelativePath, ResolutionError>> WriteAsync(Conflict conflict, SyncJob job, LocalSnapshot local, RelativePath target, Stream content, CancellationToken cancellationToken)
    {
        Result<LocalSnapshot, ProviderError> written;
        await using (content.ConfigureAwait(false)) written = await files.WriteAsync(job.LocalRootPath, target, content, local.ModifiedUtc, cancellationToken);
        if (written is Fail<LocalSnapshot, ProviderError> writeFailure) return Refused(conflict, writeFailure.Error);

        var snapshot = new LocalSnapshot(target, local.Size, local.ModifiedUtc, null, local.Fingerprint);
        var recorded = await observations.RecordAsync(conflict.SyncJobId, [snapshot], [], timeProvider.GetUtcNow(), cancellationToken);

        return recorded is Fail<Unit, StoreError> recordFailure ? new Fail<RelativePath, ResolutionError>(new ResolutionStoreFailed(recordFailure.Error)) : new Ok<RelativePath, ResolutionError>(target);
    }

    private static Fail<RelativePath, ResolutionError> Refused(Conflict conflict, ProviderError error) => new(new KeepBothCopyFailed(conflict.Id, error.Value?.ToString() ?? "unknown"));
}
