using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;

namespace AStarDev.WallhavenScraper.CloudSync;

/// <summary>
/// Finds the save roots outside every CloudSync sync scope, from <see cref="GetSyncJobs"/> and <see cref="GetSyncScopes"/>. A root is inside when it lies in
/// a job's local root and the most specific scope covering it is selected, not excluded, as the Daemon decides for a file. A warning only: it blocks nothing.
/// </summary>
/// <param name="clients">Creates an IPC client for each check.</param>
internal sealed class SaveRootCheck(Func<IIpcClient> clients)
{
    private const string DriveRootAlias = "root";

    /// <summary>Checks <paramref name="roots"/>; blank roots are skipped.</summary>
    /// <returns>The roots outside every sync scope, in the order given; or the failure, when the Daemon is not reachable or cannot list its jobs and scopes.</returns>
    public async Task<Result<IReadOnlyList<string>, IpcError>> CheckAsync(IReadOnlyList<string> roots, CancellationToken cancellationToken)
    {
        string[] set = [.. roots.Where(root => !string.IsNullOrWhiteSpace(root))];
        if (set.Length == 0) return new Ok<IReadOnlyList<string>, IpcError>([]);

        var opened = await DaemonConnection.OpenAsync(clients, cancellationToken);
        if (opened is Fail<IIpcClient, IpcError> down) return new Fail<IReadOnlyList<string>, IpcError>(down.Error);

        await using (var client = ((Ok<IIpcClient, IpcError>)opened).Value)
        {
            var jobs = await client.QueryAsync(new GetSyncJobs(), cancellationToken);
            if (jobs is Fail<SyncJobsView, IpcError> unlisted) return new Fail<IReadOnlyList<string>, IpcError>(unlisted.Error);

            var inside = new HashSet<string>(StringComparer.Ordinal);
            foreach (var job in ((Ok<SyncJobsView, IpcError>)jobs).Value.Jobs)
            {
                var scopes = await client.QueryAsync(new GetSyncScopes(job.Id), cancellationToken);
                if (scopes is Fail<SyncScopesView, IpcError> unscoped) return new Fail<IReadOnlyList<string>, IpcError>(unscoped.Error);

                inside.UnionWith(set.Where(root => Covers(job.LocalRootPath, ((Ok<SyncScopesView, IpcError>)scopes).Value.Scopes, root)));
            }

            return new Ok<IReadOnlyList<string>, IpcError>([.. set.Where(root => !inside.Contains(root))]);
        }
    }

    private static bool Covers(string localRoot, IReadOnlyList<SyncScopeView> scopes, string root)
    {
        var relative = Path.GetRelativePath(Path.GetFullPath(localRoot), Path.GetFullPath(root));
        if (relative == ".." || relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal) || Path.IsPathRooted(relative)) return false;

        var path = relative == "." ? string.Empty : relative.Replace(Path.DirectorySeparatorChar, '/');

        return scopes
            .Where(scope => scope.RemoteRootId == DriveRootAlias || Contains(scope.Path.Trim('/'), path))
            .OrderByDescending(scope => scope.Path.Trim('/').Length)
            .ThenByDescending(scope => scope.IsExcluded)
            .FirstOrDefault() is { IsExcluded: false };
    }

    private static bool Contains(string folder, string path)
        => folder.Length > 0 && (path == folder || path.StartsWith($"{folder}/", StringComparison.Ordinal));
}
