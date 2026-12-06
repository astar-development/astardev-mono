using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Answers <see cref="GetSyncScopes"/> from the <see cref="ISyncScopeStore"/> and the job's local root.</summary>
internal sealed class SyncScopesQuery(ISyncScopeStore store, ISyncJobStore jobs)
{
    /// <summary>Lists a job's included and excluded folders and the local folders it does not synchronise.</summary>
    /// <returns>The scopes ordered by folder id and the unsynced local top-level folders, both empty for an unknown job, or <see cref="HandlerFailed"/> carrying the store's failure worded for the user. A local root that cannot be read lists no unsynced folders. Cancellation propagates as
    /// <see cref="OperationCanceledException"/>.</returns>
    public async Task<Result<SyncScopesView, IpcError>> HandleAsync(GetSyncScopes query, CancellationToken cancellationToken)
        => await store.ListAsync(new SyncJobId(query.SyncJobId), cancellationToken) switch
        {
            Ok<IReadOnlyList<SyncScope>, StoreError> scopes => await ViewAsync(query, scopes.Value, cancellationToken),
            Fail<IReadOnlyList<SyncScope>, StoreError> fail => Failed(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    private async Task<Result<SyncScopesView, IpcError>> ViewAsync(GetSyncScopes query, IReadOnlyList<SyncScope> scopes, CancellationToken cancellationToken)
        => await jobs.GetAsync(new SyncJobId(query.SyncJobId), cancellationToken) switch
        {
            Ok<SyncJob, StoreError> job => new Ok<SyncScopesView, IpcError>(ViewOf(scopes, UnsyncedFolders(job.Value.LocalRootPath, scopes))),
            Fail<SyncJob, StoreError> { Error.Value: SyncJobNotFound } => new Ok<SyncScopesView, IpcError>(ViewOf(scopes, [])),
            Fail<SyncJob, StoreError> fail => Failed(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    private static SyncScopesView ViewOf(IReadOnlyList<SyncScope> scopes, IReadOnlyList<string> unsynced)
        => new([.. scopes.Select(scope => new SyncScopeView(scope.RemoteRootId.Value) { Path = scope.Path.Value ?? string.Empty, IsExcluded = scope.IsExcluded })], unsynced);

    private static Fail<SyncScopesView, IpcError> Failed(StoreError error) => new(new HandlerFailed(StoreErrorMessages.Describe(error, "read", "folder selection")));

    private static IReadOnlyList<string> UnsyncedFolders(string localRoot, IReadOnlyList<SyncScope> scopes)
        => Try.Run(() => Directory.EnumerateDirectories(localRoot).Select(Path.GetFileName).OfType<string>().ToList()) switch
        {
            Success<List<string>> names => [.. names.Value.Where(name => IsUnsynced(scopes, new RelativePath(name))).Order(StringComparer.OrdinalIgnoreCase)],
            Failure<List<string>> => [],
            _ => throw new InvalidOperationException("Unexpected exceptional type.")
        };

    private static bool IsUnsynced(IReadOnlyList<SyncScope> scopes, RelativePath folder)
        => !ScopeCoverage.Covers(scopes, folder) && !ScopeCoverage.Touches(scopes, folder);
}
