namespace AStarDev.CloudSync.Domain;

/// <summary>Decides whether a path lies inside the scopes of a job. Pure: no I/O, no state.</summary>
public static class ScopeCoverage
{
    private const string DriveRootAlias = "root";

    /// <summary>Tells whether the most specific scope covering a path includes it.</summary>
    /// <param name="scopes">The scopes of the job; an empty list covers nothing, so nothing synchronises before the user selects a folder.</param>
    /// <param name="path">A file or folder path from the drive root.</param>
    /// <returns><see langword="true"/> when the most specific matching scope includes <paramref name="path"/>. Names are compared case-sensitively and only whole path segments match, so <c>Docs</c> does not cover <c>Docs2</c>.</returns>
    public static bool Covers(IReadOnlyList<SyncScope> scopes, RelativePath path)
        => scopes
            .Where(scope => Matches(scope, path))
            .OrderByDescending(scope => scope.Path.Value?.Length ?? 0)
            .ThenByDescending(scope => scope.IsExcluded)
            .FirstOrDefault() is { IsExcluded: false };

    /// <summary>Tells whether a folder is the path of a scope or lies above one, so it is partly synchronised although no scope covers it.</summary>
    /// <param name="scopes">The scopes of the job.</param>
    /// <param name="folder">A folder path from the drive root.</param>
    /// <returns><see langword="true"/> when some scope's non-empty path is <paramref name="folder"/> or below it.</returns>
    public static bool Touches(IReadOnlyList<SyncScope> scopes, RelativePath folder)
        => scopes.Any(scope => !scope.IsExcluded && Contains(folder.Value, scope.Path.Value) && Covers(scopes, scope.Path));

    private static bool Matches(SyncScope scope, RelativePath path)
        => scope.RemoteRootId.Value == DriveRootAlias || Contains(scope.Path.Value, path.Value);

    private static bool Contains(string? folder, string? path)
        => !string.IsNullOrEmpty(folder) && !string.IsNullOrEmpty(path) && (path == folder || path.StartsWith($"{folder}/", StringComparison.Ordinal));
}
