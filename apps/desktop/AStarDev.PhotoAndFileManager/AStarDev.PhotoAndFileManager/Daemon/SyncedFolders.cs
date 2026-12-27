using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;

namespace AStarDev.PhotoAndFileManager.Daemon;

/// <summary>Asks CloudSync which paths lie in a folder it synchronises.</summary>
/// <param name="create">Creates a new, unconnected IPC client.</param>
/// <param name="patience">How long to wait for CloudSync; ten seconds when left out.</param>
internal sealed class SyncedFolders(Func<IIpcClient> create, TimeSpan? patience = null)
{
    /// <summary>The paths outside every synced folder; a relative path always is.</summary>
    /// <param name="paths">The absolute paths to check.</param>
    /// <returns>Those paths; or the failure when CloudSync cannot be reached, is too slow, is in recovery mode or cannot list every job and scope, and then nothing is known about any path.</returns>
    public async Task<Result<HashSet<string>, IpcError>> OutsideAsync(IReadOnlyCollection<string> paths, CancellationToken cancellationToken)
    {
        using var limited = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limited.CancelAfter(patience ?? TimeSpan.FromSeconds(10));
        try
        {
            return await AskAsync(paths, limited.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (IpcError)new ConnectionLost("CloudSync did not answer in time.");
        }
    }

    private Task<Result<HashSet<string>, IpcError>> AskAsync(IReadOnlyCollection<string> paths, CancellationToken cancellationToken)
        => DaemonConnection.OpenAsync(create, cancellationToken).BindAsync(async Task<Result<HashSet<string>, IpcError>> (client) =>
        {
            await using (client)
            {
                // Refused in recovery mode, when a damaged database could leave out a job or folder; the lists below are not.
                if (await client.QueryAsync(new ListImageFiles(Take: 1, IncludeVideos: true, IncludeOtherFiles: true), cancellationToken) is Fail<ImageFilePage, IpcError> unusable) return unusable.Error;

                var listed = await client.QueryAsync(new GetSyncJobs(), cancellationToken);
                if (listed is Fail<SyncJobsView, IpcError> unlisted) return unlisted.Error;

                var outside = paths.ToHashSet(StringComparer.Ordinal);
                foreach (var job in ((Ok<SyncJobsView, IpcError>)listed).Value.Jobs)
                {
                    var scoped = await client.QueryAsync(new GetSyncScopes(job.Id), cancellationToken);
                    if (scoped is Fail<SyncScopesView, IpcError> unscoped) return unscoped.Error;

                    List<SyncScope> scopes = [.. ((Ok<SyncScopesView, IpcError>)scoped).Value.Scopes
                        .Select(scope => new SyncScope(new SyncJobId(job.Id), new RemoteItemId(scope.RemoteRootId), new RelativePath(scope.Path.Trim('/'))) { IsExcluded = scope.IsExcluded })];
                    _ = outside.RemoveWhere(path => Below(job.LocalRootPath, path) is { } relative && ScopeCoverage.Covers(scopes, relative));
                }

                return outside;
            }
        });

    // The path below the root, with / separators; null when it is relative or lies elsewhere.
    private static RelativePath? Below(string root, string path)
    {
        if (!Path.IsPathFullyQualified(path)) return null;

        var relative = Path.GetRelativePath(Path.GetFullPath(root), Path.GetFullPath(path));

        return relative is "." or ".." || relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal) || Path.IsPathRooted(relative)
            ? null
            : new RelativePath(relative.Replace(Path.DirectorySeparatorChar, '/'));
    }
}
