using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Net;
using System.Net.Http.Json;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.OneDrive;

/// <summary>
/// Works out where each item of a Graph page sits in the drive from the parent ids and names Graph sends, because OneDrive Personal leaves the parent path out of delta responses.
/// Folder paths are remembered between pages in a map capped at <see cref="MaxRememberedFolders"/>. The map is only a cache: a folder it does not hold is read from Graph and its own parents followed, so a restart or an eviction costs requests, never a wrong path.
/// </summary>
/// <param name="client">Authorised client whose base address is the Graph root.</param>
/// <param name="telemetry">Receives a span and a request count per parent fetched.</param>
internal sealed class PathResolver(HttpClient client, OneDriveTelemetry telemetry)
{
    private const string RootMarker = "root:";
    private const string DriveRootAlias = "root";
    private const int MaxRememberedFolders = 100_000;

    private readonly ConcurrentDictionary<string, string> folders = new();

    /// <summary>Resolves the drive-relative path of every live item below the sync root, so an item of a scope folder keeps the folder in its path.</summary>
    /// <param name="root">The sync root. Only items below it are returned; the drive root alias <c>root</c> admits every item.</param>
    /// <param name="items">One page of items in the order Graph sent them. A child may precede its parent, on this page or one not yet seen.</param>
    /// <param name="cancellationToken">Cancelling abandons the fetches and propagates as <see cref="OperationCanceledException"/>.</param>
    /// <returns>The path from the drive root by item id. An item is left out when it is deleted, is the sync root itself, lies outside the sync root, or has a parent Graph no longer knows. Otherwise the <see cref="ProviderError"/> of the first parent fetch that failed.</returns>
    public async Task<Result<IReadOnlyDictionary<string, string>, ProviderError>> ResolveAsync(RemoteItemId root, IReadOnlyList<GraphDriveItem> items, CancellationToken cancellationToken)
    {
        var live = items.Where(item => item.Deleted is null).ToList();
        var pageFolders = live.Where(item => item.Folder is not null).GroupBy(item => item.Id).ToDictionary(group => group.Key, group => group.Last());
        var memo = new Dictionary<string, Option<string>>();
        var before = pageFolders.Keys.Where(folders.ContainsKey).ToDictionary(id => id, id => folders[id]);

        return await SettleFoldersAsync(pageFolders, memo, cancellationToken)
            .BindAsync(_ => SettleMovedAsync(before, pageFolders, memo, cancellationToken))
            .BindAsync(_ => RootPathAsync(root, pageFolders, memo, cancellationToken))
            .BindAsync(rootPath => rootPath.Match(
                path => ResolveBelowAsync(path, live, pageFolders, memo, cancellationToken),
                () => Task.FromResult<Result<IReadOnlyDictionary<string, string>, ProviderError>>(new Ok<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>()))))
            .ConfigureAwait(false);
    }

    private Task<Result<Unit, ProviderError>> SettleMovedAsync(Dictionary<string, string> before, Dictionary<string, GraphDriveItem> pageFolders, Dictionary<string, Option<string>> memo, CancellationToken cancellationToken)
    {
        if (!before.Any(pair => memo[pair.Key].Match(path => path != pair.Value, () => true))) return Task.FromResult<Result<Unit, ProviderError>>(new Ok<Unit>(default));

        folders.Clear();

        return SettleFoldersAsync(pageFolders, memo, cancellationToken);
    }

    private Task<Result<Option<string>, ProviderError>> RootPathAsync(RemoteItemId root, Dictionary<string, GraphDriveItem> pageFolders, Dictionary<string, Option<string>> memo, CancellationToken cancellationToken)
        => root.Value == DriveRootAlias ? Task.FromResult(Found(string.Empty)) : FolderPathAsync(root.Value, pageFolders, memo, cancellationToken);

    private async Task<Result<IReadOnlyDictionary<string, string>, ProviderError>> ResolveBelowAsync(string rootPath, List<GraphDriveItem> live, Dictionary<string, GraphDriveItem> pageFolders, Dictionary<string, Option<string>> memo, CancellationToken cancellationToken)
    {
        Result<ImmutableDictionary<string, string>, ProviderError> resolved = new Ok<ImmutableDictionary<string, string>>(ImmutableDictionary<string, string>.Empty);
        foreach (var item in live)
            resolved = await resolved.BindAsync(found => ItemPathAsync(item, pageFolders, memo, cancellationToken).MapAsync(path => WithPath(found, item.Id, rootPath, path))).ConfigureAwait(false);

        return resolved.Map(found => (IReadOnlyDictionary<string, string>)found);
    }

    private static ImmutableDictionary<string, string> WithPath(ImmutableDictionary<string, string> resolved, string id, string rootPath, Option<string> path)
        => path.Value is Some<string> full && IsBelow(rootPath, full.Value) ? resolved.SetItem(id, full.Value) : resolved;

    private async Task<Result<Unit, ProviderError>> SettleFoldersAsync(Dictionary<string, GraphDriveItem> pageFolders, Dictionary<string, Option<string>> memo, CancellationToken cancellationToken)
    {
        memo.Clear();

        foreach (var id in pageFolders.Keys)
            if (await FolderPathAsync(id, pageFolders, memo, cancellationToken).ConfigureAwait(false) is Fail<ProviderError> fail) return fail;

        return new Ok<Unit>(default);
    }

    private async Task<Result<Option<string>, ProviderError>> FolderPathAsync(string id, Dictionary<string, GraphDriveItem> pageFolders, Dictionary<string, Option<string>> memo, CancellationToken cancellationToken)
    {
        if (memo.TryGetValue(id, out var known)) return new Ok<Option<string>>(known);
        if (pageFolders.TryGetValue(id, out var listed)) return Remember(id, await ItemPathAsync(listed, pageFolders, memo, cancellationToken).ConfigureAwait(false), memo);
        if (folders.TryGetValue(id, out var cached)) return Found(cached);

        var fetched = await FetchAsync(id, cancellationToken).BindAsync(item => item.Match(found => ItemPathAsync(found, pageFolders, memo, cancellationToken), () => Task.FromResult(Absent()))).ConfigureAwait(false);

        return Remember(id, fetched, memo);
    }

    private async Task<Result<Option<string>, ProviderError>> ItemPathAsync(GraphDriveItem item, Dictionary<string, GraphDriveItem> pageFolders, Dictionary<string, Option<string>> memo, CancellationToken cancellationToken)
    {
        if (item.Folder is not null && item.ParentReference?.Id is null && item.ParentReference?.Path is null) return Found(string.Empty);

        var parent = await ParentPathAsync(item, pageFolders, memo, cancellationToken).ConfigureAwait(false);

        return parent.Map(found => found.Map(path => path.Length == 0 ? item.Name : $"{path}/{item.Name}"));
    }

    private Task<Result<Option<string>, ProviderError>> ParentPathAsync(GraphDriveItem item, Dictionary<string, GraphDriveItem> pageFolders, Dictionary<string, Option<string>> memo, CancellationToken cancellationToken)
        => Option.FromNullable(item.ParentReference?.Path).Bind(FromPath).Match(
            fromPath => Task.FromResult(Found(fromPath)),
            () => Option.FromNullable(item.ParentReference?.Id).Match(parentId => FolderPathAsync(parentId, pageFolders, memo, cancellationToken), () => Task.FromResult(Found(string.Empty))));

    private Result<Option<string>, ProviderError> Remember(string id, Result<Option<string>, ProviderError> path, Dictionary<string, Option<string>> memo)
        => path.Tap(found => Store(id, found, memo));

    private void Store(string id, Option<string> path, Dictionary<string, Option<string>> memo)
    {
        memo[id] = path;
        if (path.Value is not Some<string> found) return;

        if (folders.Count >= MaxRememberedFolders) folders.Clear();
        folders[id] = found.Value;
    }

    private static Result<Option<string>, ProviderError> Found(string path) => new Ok<Option<string>>(Option.Some(path));

    private static Result<Option<string>, ProviderError> Absent() => new Ok<Option<string>>(Option.None<string>());

    private async Task<Result<Option<GraphDriveItem>, ProviderError>> FetchAsync(string id, CancellationToken cancellationToken)
    {
        using var span = telemetry.StartPage();
        telemetry.RecordRequest();
        var outcome = await Try.RunAsync(token => GetItemAsync(id, token), cancellationToken).ConfigureAwait(false);
        Result<Option<GraphDriveItem>, ProviderError> item = outcome switch
        {
            Success<Result<Option<GraphDriveItem>, ProviderError>> success => success.Value,
            Failure<Result<Option<GraphDriveItem>, ProviderError>> failure => new Fail<ProviderError>(AuthenticationErrors.From(failure.Exception))
        };

        return item.TapError(_ => telemetry.RecordFailure());
    }

    private async Task<Result<Option<GraphDriveItem>, ProviderError>> GetItemAsync(string id, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync($"me/drive/items/{Uri.EscapeDataString(id)}?$select=id,name,parentReference,folder", cancellationToken).ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.NotFound) return new Ok<Option<GraphDriveItem>>(Option.None<GraphDriveItem>());
        if (!response.IsSuccessStatusCode) return new Fail<ProviderError>(GraphErrors.From(response));

        return new Ok<Option<GraphDriveItem>>(Option.FromNullable(await response.Content.ReadFromJsonAsync<GraphDriveItem>(GraphJson.Options, cancellationToken).ConfigureAwait(false)));
    }

    private static Option<string> FromPath(string parentPath)
    {
        var markerAt = parentPath.IndexOf(RootMarker, StringComparison.Ordinal);

        return markerAt < 0 ? Option.None<string>() : Option.Some(parentPath[(markerAt + RootMarker.Length)..].Trim('/'));
    }

    private static bool IsBelow(string rootPath, string full)
        => full.Length > 0 && (rootPath.Length == 0 || full.StartsWith($"{rootPath}/", StringComparison.Ordinal));
}
