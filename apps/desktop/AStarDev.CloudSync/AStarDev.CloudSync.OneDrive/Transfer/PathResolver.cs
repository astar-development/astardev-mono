using System.Collections.Immutable;
using System.Net;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.OneDrive;

/// <summary>
/// Works out where each item of a Graph page sits in the drive from the parent ids and names Graph sends, because OneDrive Personal leaves the parent path out of delta responses.
/// Folder paths are remembered between pages in an immutable map capped at <see cref="MaxRememberedFolders"/>; each resolve builds a new map and swaps it in once it succeeds, so concurrent resolves never see a half-written one and the last to finish wins.
/// The map is only a cache: a folder it does not hold is read from Graph and its own parents followed, so a restart or an eviction costs requests, never a wrong path.
/// </summary>
/// <param name="client">Authorised client whose base address is the Graph root.</param>
/// <param name="telemetry">Receives a span and a request count per parent fetched.</param>
internal sealed class PathResolver(HttpClient client, OneDriveTelemetry telemetry)
{
    private const string RootMarker = "root:";
    private const string DriveRootAlias = "root";
    private const string FileFields = "id,name,size,lastModifiedDateTime,createdDateTime,parentReference,folder,file,deleted";
    private const int MaxRememberedFolders = 100_000;

    private ImmutableDictionary<string, string> folders = [];

    /// <summary>Resolves the drive-relative path of every live item below the sync root, so an item of a scope folder keeps the folder in its path.</summary>
    /// <param name="root">The sync root. Only items below it are returned; the drive root alias <c>root</c> admits every item.</param>
    /// <param name="items">One page of items in the order Graph sent them. A child may precede its parent, on this page or one not yet seen.</param>
    /// <param name="cancellationToken">Cancelling abandons the fetches and propagates as <see cref="OperationCanceledException"/>.</param>
    /// <returns>The path from the drive root by item id. An item is left out when it is deleted, is the sync root itself, lies outside the sync root, or has a parent Graph no longer knows. Otherwise the <see cref="ProviderError"/> of the first parent fetch that failed, in which case the remembered
    /// folders stay as they were.</returns>
    public async Task<Result<IReadOnlyDictionary<string, string>, ProviderError>> ResolveAsync(RemoteItemId root, IReadOnlyList<GraphDriveItem> items, CancellationToken cancellationToken)
    {
        var live = items.Where(item => item.Deleted is null).ToList();
        var pageFolders = live.Where(item => item.Folder is not null).GroupBy(item => item.Id).ToDictionary(group => group.Key, group => group.Last());
        var start = new Lookup([], folders);
        var before = pageFolders.Keys.Where(start.Folders.ContainsKey).ToDictionary(id => id, id => start.Folders[id]);

        var outcome = await SettleFoldersAsync(pageFolders, start, cancellationToken)
            .BindAsync(settled => Moved(before, settled) ? SettleFoldersAsync(pageFolders, Lookup.Empty, cancellationToken) : Task.FromResult<Result<Lookup, ProviderError>>(new Ok<Lookup, ProviderError>(settled)))
            .BindAsync(settled => RootPathAsync(root, pageFolders, settled, cancellationToken))
            .BindAsync(rooted => rooted.Path.Match(
                path => ResolveBelowAsync(path, live, pageFolders, rooted.Lookup, cancellationToken),
                () => Task.FromResult<Result<Resolved, ProviderError>>(new Ok<Resolved, ProviderError>(new Resolved([], rooted.Lookup)))))
            .TapAsync(resolved => folders = resolved.Lookup.Folders)
            .ConfigureAwait(false);

        return outcome.Map(resolved => (IReadOnlyDictionary<string, string>)resolved.Paths);
    }

    /// <summary>Finds where one folder sits, from Graph and never from the remembered folders, which it leaves as they were.</summary>
    /// <param name="folder">The folder's Graph id.</param>
    /// <param name="cancellationToken">Cancelling abandons the fetches and propagates as <see cref="OperationCanceledException"/>.</param>
    /// <returns>The path from the drive root; none when Graph has no such item, it is a file or the root itself, or one of its parents is gone. Otherwise the <see cref="ProviderError"/> of the first fetch that failed.</returns>
    public async Task<Result<Option<RelativePath>, ProviderError>> FindFolderAsync(RemoteItemId folder, CancellationToken cancellationToken)
    {
        var located = await FetchAsync(folder.Value, cancellationToken)
            .BindAsync(fetched => fetched is Option<GraphDriveItem>.Some { Value: { Folder: not null, ParentReference: { } parent } found } && (parent.Id is not null || parent.Path is not null)
                ? ItemPathAsync(found, [], Lookup.Empty, cancellationToken)
                : Task.FromResult<Result<Located, ProviderError>>(new Ok<Located, ProviderError>(new Located(Option.None<string>(), Lookup.Empty))))
            .ConfigureAwait(false);

        return located.Map(settled => settled.Path.Map(path => new RelativePath(path)));
    }

    /// <summary>Reads one file afresh, with its path from the drive root, leaving the remembered folders as they were.</summary>
    /// <param name="address">Where Graph finds the item below <c>me/drive/</c>: <c>items/{id}</c> or <c>root:/{path}</c>.</param>
    /// <param name="cancellationToken">Cancelling abandons the fetches and propagates as <see cref="OperationCanceledException"/>.</param>
    /// <returns>The file; none when Graph answers 404, reports the item as deleted, or it is a folder. A file whose parent is gone is <see cref="Transient"/>, because none would be taken as a delete. Otherwise the <see cref="ProviderError"/> of the first fetch that failed.</returns>
    public async Task<Result<Option<ProviderItem>, ProviderError>> FindFileAsync(string address, CancellationToken cancellationToken)
        => await FetchAtAsync($"me/drive/{address}?$select={FileFields}", cancellationToken)
            .BindAsync(fetched => fetched is Option<GraphDriveItem>.Some { Value: { Folder: null, Deleted: null } file }
                ? PlacedAsync(file, cancellationToken)
                : Task.FromResult<Result<Option<ProviderItem>, ProviderError>>(new Ok<Option<ProviderItem>, ProviderError>(Option.None<ProviderItem>())))
            .ConfigureAwait(false);

    private async Task<Result<Option<ProviderItem>, ProviderError>> PlacedAsync(GraphDriveItem file, CancellationToken cancellationToken)
        => (await ItemPathAsync(file, [], Lookup.Empty, cancellationToken).ConfigureAwait(false)).Bind(located => located.Path.Match<Result<Option<ProviderItem>, ProviderError>>(
            path => new Ok<Option<ProviderItem>, ProviderError>(Option.Some(DriveItemMapping.ToProviderItem(file, path))),
            () => new Fail<Option<ProviderItem>, ProviderError>(new Transient($"The folder of item {file.Id} could not be found."))));

    private static bool Moved(Dictionary<string, string> before, Lookup settled) => before.Any(pair => settled.Memo[pair.Key].Match(path => path != pair.Value, () => true));

    private Task<Result<Located, ProviderError>> RootPathAsync(RemoteItemId root, Dictionary<string, GraphDriveItem> pageFolders, Lookup lookup, CancellationToken cancellationToken)
        => root.Value == DriveRootAlias ? Task.FromResult(Found(string.Empty, lookup)) : FolderPathAsync(root.Value, pageFolders, lookup, cancellationToken);

    private Task<Result<Resolved, ProviderError>> ResolveBelowAsync(string rootPath, List<GraphDriveItem> live, Dictionary<string, GraphDriveItem> pageFolders, Lookup lookup, CancellationToken cancellationToken)
        => live.FoldAsync(new Resolved([], lookup), async (resolved, item) => (await ItemPathAsync(item, pageFolders, resolved.Lookup, cancellationToken).ConfigureAwait(false)).Map(located => new Resolved(WithPath(resolved.Paths, item.Id, rootPath, located.Path), located.Lookup)));

    private static ImmutableDictionary<string, string> WithPath(ImmutableDictionary<string, string> resolved, string id, string rootPath, Option<string> path)
        => path is Option<string>.Some full && IsBelow(rootPath, full.Value) ? resolved.SetItem(id, full.Value) : resolved;

    private Task<Result<Lookup, ProviderError>> SettleFoldersAsync(Dictionary<string, GraphDriveItem> pageFolders, Lookup lookup, CancellationToken cancellationToken)
        => pageFolders.Keys.FoldAsync(lookup with { Memo = [] }, async (current, id) => (await FolderPathAsync(id, pageFolders, current, cancellationToken).ConfigureAwait(false)).Map(located => located.Lookup));

    private async Task<Result<Located, ProviderError>> FolderPathAsync(string id, Dictionary<string, GraphDriveItem> pageFolders, Lookup lookup, CancellationToken cancellationToken)
    {
        if (lookup.Memo.TryGetValue(id, out var known)) return new Ok<Located, ProviderError>(new Located(known, lookup));
        if (pageFolders.TryGetValue(id, out var listed)) return (await ItemPathAsync(listed, pageFolders, lookup, cancellationToken).ConfigureAwait(false)).Map(located => Remembered(id, located));
        if (lookup.Folders.TryGetValue(id, out var cached)) return Found(cached, lookup);

        var fetched = await FetchAsync(id, cancellationToken)
            .BindAsync(item => item.Match(found => ItemPathAsync(found, pageFolders, lookup, cancellationToken), () => Task.FromResult<Result<Located, ProviderError>>(new Ok<Located, ProviderError>(new Located(Option.None<string>(), lookup)))))
            .ConfigureAwait(false);

        return fetched.Map(located => Remembered(id, located));
    }

    private async Task<Result<Located, ProviderError>> ItemPathAsync(GraphDriveItem item, Dictionary<string, GraphDriveItem> pageFolders, Lookup lookup, CancellationToken cancellationToken)
    {
        if (item.Folder is not null && item.ParentReference?.Id is null && item.ParentReference?.Path is null) return Found(string.Empty, lookup);

        var parent = await ParentPathAsync(item, pageFolders, lookup, cancellationToken).ConfigureAwait(false);

        return parent.Map(located => located with { Path = located.Path.Map(path => path.Length == 0 ? item.Name : $"{path}/{item.Name}") });
    }

    private Task<Result<Located, ProviderError>> ParentPathAsync(GraphDriveItem item, Dictionary<string, GraphDriveItem> pageFolders, Lookup lookup, CancellationToken cancellationToken)
        => Option.FromNullable(item.ParentReference?.Path).Bind(FromPath).Match(
            fromPath => Task.FromResult(Found(fromPath, lookup)),
            () => Option.FromNullable(item.ParentReference?.Id).Match(parentId => FolderPathAsync(parentId, pageFolders, lookup, cancellationToken), () => Task.FromResult(Found(string.Empty, lookup))));

    private static Located Remembered(string id, Located located) => located with { Lookup = located.Lookup.Remember(id, located.Path) };

    private static Result<Located, ProviderError> Found(string path, Lookup lookup) => new Ok<Located, ProviderError>(new Located(Option.Some(path), lookup));

    private Task<Result<Option<GraphDriveItem>, ProviderError>> FetchAsync(string id, CancellationToken cancellationToken)
        => FetchAtAsync($"me/drive/items/{Uri.EscapeDataString(id)}?$select=id,name,parentReference,folder", cancellationToken);

    private async Task<Result<Option<GraphDriveItem>, ProviderError>> FetchAtAsync(string url, CancellationToken cancellationToken)
    {
        using var span = telemetry.StartPage();
        telemetry.RecordRequest();
        var outcome = await Try.RunAsync(token => GetItemAsync(url, token), cancellationToken).ConfigureAwait(false);
        var item = outcome switch
        {
            Success<Result<Option<GraphDriveItem>, ProviderError>> success => success.Value,
            Failure<Result<Option<GraphDriveItem>, ProviderError>> failure => new Fail<Option<GraphDriveItem>, ProviderError>(AuthenticationErrors.From(failure.Exception)),
            _ => throw new InvalidOperationException("Unexpected exceptional type.")
        };

        return item.TapError(_ => telemetry.RecordFailure());
    }

    private async Task<Result<Option<GraphDriveItem>, ProviderError>> GetItemAsync(string url, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(url, cancellationToken).ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.NotFound) return new Ok<Option<GraphDriveItem>, ProviderError>(Option.None<GraphDriveItem>());
        if (!response.IsSuccessStatusCode) return new Fail<Option<GraphDriveItem>, ProviderError>(GraphErrors.From(response));

        return new Ok<Option<GraphDriveItem>, ProviderError>(Option.FromNullable(await response.Content.ReadFromJsonAsync<GraphDriveItem>(GraphJson.Options, cancellationToken).ConfigureAwait(false)));
    }

    private static Option<string> FromPath(string parentPath)
    {
        var markerAt = parentPath.IndexOf(RootMarker, StringComparison.Ordinal);

        return markerAt < 0 ? Option.None<string>() : Option.Some(parentPath[(markerAt + RootMarker.Length)..].Trim('/'));
    }

    private static bool IsBelow(string rootPath, string full)
        => full.Length > 0 && (rootPath.Length == 0 || full.StartsWith($"{rootPath}/", StringComparison.Ordinal));

    /// <summary>The folder paths one resolve has worked out so far: <paramref name="Memo"/> for this page, absent paths included, and <paramref name="Folders"/> to keep for later pages. Each step returns a new one.</summary>
    /// <param name="Memo">The path of every folder settled on this page, or none when Graph no longer knows it.</param>
    /// <param name="Folders">The remembered folder paths, capped at <see cref="MaxRememberedFolders"/>.</param>
    private sealed record Lookup(ImmutableDictionary<string, Option<string>> Memo, ImmutableDictionary<string, string> Folders)
    {
        /// <summary>No folder settled and none remembered, used after a folder moved so no stale path survives.</summary>
        public static Lookup Empty { get; } = new([], []);

        /// <summary>Settles a folder on this page and remembers a known path for later pages, starting the remembered map afresh once it is full.</summary>
        /// <param name="id">The folder.</param>
        /// <param name="path">Its path, or none when Graph no longer knows it; none is settled but not remembered.</param>
        /// <returns>A new lookup; this one is unchanged.</returns>
        public Lookup Remember(string id, Option<string> path)
            => path is Option<string>.Some known
                ? new Lookup(Memo.SetItem(id, path), (Folders.Count >= MaxRememberedFolders ? [] : Folders).SetItem(id, known.Value))
                : this with { Memo = Memo.SetItem(id, path) };
    }

    /// <summary>A path worked out for one item, with the lookup as it stands after working it out.</summary>
    /// <param name="Path">The path from the drive root, or none when a parent is gone.</param>
    /// <param name="Lookup">The lookup after this step.</param>
    private sealed record Located(Option<string> Path, Lookup Lookup);

    /// <summary>The paths of the page's items found so far, with the lookup after finding them.</summary>
    /// <param name="Paths">The path of each item below the sync root, by item id.</param>
    /// <param name="Lookup">The lookup after this step.</param>
    private sealed record Resolved(ImmutableDictionary<string, string> Paths, Lookup Lookup);
}
