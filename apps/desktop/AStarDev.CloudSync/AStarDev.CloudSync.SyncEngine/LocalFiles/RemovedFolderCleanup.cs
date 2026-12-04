using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Errors;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.SyncEngine;

/// <summary>
/// Removes the local folders left behind by remote folder deletes, once the work planned under them has finished. It runs after planning, so the operations and conflicts of a delete exist before its folders are judged.
/// It removes empty folders only, deepest first.
/// </summary>
internal sealed class RemovedFolderCleanup(ISyncJobStore jobs, ISyncScopeStore scopes, IRemovedFolderStore removed, ILocalFileStore files, ILogger<RemovedFolderCleanup> logger)
{
    /// <summary>Deals with every recorded folder of a job. A record is kept while work is unfinished under the folder, or when the disk refuses to remove it or a folder below it; otherwise the folder is removed if it may be and is empty, and the record is dropped.</summary>
    /// <param name="syncJobId">The job to clean up.</param>
    /// <param name="cancellationToken">Cancelling stops before the next folder and surfaces as <see cref="OperationCanceledException"/>; the records stay.</param>
    /// <returns>Success, also when the disk refused a folder, or the <see cref="StoreError"/> that stopped the cleanup.</returns>
    public Task<Result<Unit, StoreError>> RunAsync(SyncJobId syncJobId, CancellationToken cancellationToken)
        => removed.ListAsync(syncJobId, cancellationToken).BindAsync(folders => folders.Count == 0
            ? Task.FromResult<Result<Unit, StoreError>>(new Ok<Unit, StoreError>(Unit.Instance))
            : jobs.GetAsync(syncJobId, cancellationToken).BindAsync(job =>
                scopes.ListAsync(syncJobId, cancellationToken).BindAsync(selected =>
                    removed.ForgetAsync(syncJobId, Settle(job, selected, folders, cancellationToken), cancellationToken))));

    private List<RelativePath> Settle(SyncJob job, IReadOnlyList<SyncScope> selected, IReadOnlyList<RemovedFolder> folders, CancellationToken cancellationToken)
    {
        var settled = new List<RelativePath>();
        var refused = new List<string>();

        // Descending order puts every folder before the folders above it.
        foreach (var folder in folders.Where(folder => !folder.HasUnfinishedWork).OrderByDescending(folder => folder.Path.Value, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (refused.Any(below => below.StartsWith($"{folder.Path.Value}/", StringComparison.Ordinal))) continue;

            if (!folder.IsRemoteFolderAgain && ScopeCoverage.Covers(selected, folder.Path) && files.RemoveEmptyFolder(job.LocalRootPath, folder.Path) is Fail<Unit, ProviderError> failure)
            {
                EngineLog.FolderNotRemoved(logger, folder.Path.Value, job.Id.Value, failure.Error.Value, ErrorInfo.CodeOf(failure.Error.Value));
                refused.Add(folder.Path.Value);
                continue;
            }

            settled.Add(folder.Path);
        }

        return settled;
    }
}
