using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using System.Text;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.FakeProvider;

/// <summary>An in-memory <see cref="ICloudProvider"/> for tests and for running the daemon without OneDrive. Serves scripted or generated trees and records every upload, rename and delete.</summary>
/// <param name="pageSize">How many items a snapshot or delta page holds.</param>
internal sealed class FakeCloudProvider(int pageSize) : ICloudProvider
{
    private const string GeneratedIdPrefix = "item-";

    public static readonly RemoteItemId DefaultRoot = new("root");

    /// <inheritdoc/>
    public IReadOnlyList<ProviderFeature> Features { get; } = [ProviderFeature.SelectiveSync, ProviderFeature.DeltaSync];

    private readonly Dictionary<RemoteItemId, ItemSource> sources = [];
    private readonly Dictionary<RemoteItemId, ProviderError> failingRoots = [];
    private readonly Queue<ProviderError> scriptedFailures = new();
    private readonly Dictionary<RemoteItemId, List<ProviderItem>> children = [];
    private readonly Dictionary<RemoteItemId, List<ProviderChange>> changes = [];
    private readonly HashSet<DeltaToken> expiredTokens = [];
    private readonly Dictionary<RemoteItemId, int> listingsCompleted = [];
    private int tokensIssued;

    public Action<int>? BeforePage { get; set; }

    public ProviderDriveInfo DriveInfo { get; set; } = new(0, 0, 0, Option.None<long>());

    public bool ServeGeneratedContent { get; set; }

    /// <summary>The files <see cref="GetFileAsync"/> and <see cref="FindFileAsync"/> find, besides the listed children. Change the list to rename, edit, delete or replace one.</summary>
    public List<ProviderItem> Files { get; } = [];

    public Dictionary<RemoteItemId, byte[]> Contents { get; } = [];

    public HashSet<RemoteItemId> TransientDownloads { get; } = [];

    public List<(RelativePath Path, byte[] Content, DateTimeOffset ModifiedUtc)> Uploads { get; } = [];

    public List<(RemoteItemId ItemId, RelativePath Path)> Renames { get; } = [];

    public List<RemoteItemId> Deletes { get; } = [];

    /// <summary>Every folder <see cref="CreateFolderAsync"/> created, by path. A path created again keeps its first id.</summary>
    public Dictionary<RelativePath, RemoteItemId> CreatedFolders { get; } = [];

    public int PagesServed { get; private set; }

    public int ItemsServed { get; private set; }

    public List<string?> ResumeTokensSeen { get; } = [];

    public List<string> AccountsSeen { get; } = [];

    public void AddItem(ProviderItem item, RemoteItemId? root = null)
    {
        var key = root ?? DefaultRoot;
        if (!sources.TryGetValue(key, out var source)) sources[key] = source = ItemSource.FromList([]);

        source.Add(item);
    }

    public void AddChild(RemoteItemId parent, ProviderItem item)
    {
        if (!children.TryGetValue(parent, out var list)) children[parent] = list = [];
        list.Add(item);
    }

    public void GenerateTree(int count, RemoteItemId? root = null)
        => sources[root ?? DefaultRoot] = new ItemSource(count, index =>
        {
            var isFolder = index % 10 == 0;
            var name = isFolder ? $"folder-{index}" : $"file-{index}.txt";

            var id = $"{GeneratedIdPrefix}{index}";
            var item = new ProviderItem(new RemoteItemId(id), new RelativePath(name), isFolder ? ItemType.Folder : ItemType.File, isFolder ? 0 : index, DateTimeOffset.UnixEpoch.AddSeconds(index));

            // The hash is of the content DownloadAsync serves for a generated file.
            return isFolder ? item : item with { ContentHash = Option.Some(QuickXorHash.Compute(Encoding.UTF8.GetBytes(id)).Value) };
        });

    public void ScriptChanges(RemoteItemId root, params ProviderChange[] scripted)
    {
        if (!changes.TryGetValue(root, out var list)) changes[root] = list = [];
        list.AddRange(scripted);
    }

    public void ExpireToken(DeltaToken token) => expiredTokens.Add(token);

    public void FailRoot(RemoteItemId root, ProviderError failure) => failingRoots[root] = failure;

    public void ScriptFailures(params ProviderError[] failures)
    {
        foreach (var failure in failures)
            scriptedFailures.Enqueue(failure);
    }

    public Task<Result<ProviderAccount, ProviderError>> ConnectAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        Result<ProviderAccount, ProviderError> result = scriptedFailures.TryDequeue(out var failure)
            ? new Fail<ProviderAccount, ProviderError>(failure)
            : new Ok<ProviderAccount, ProviderError>(new ProviderAccount("fake-account", "Fake Account"));

        return Task.FromResult(result);
    }

    public Task<Result<ProviderAccount, ProviderError>> ReconnectAsync(string accountIdentifier, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult<Result<ProviderAccount, ProviderError>>(new Ok<ProviderAccount, ProviderError>(new ProviderAccount(accountIdentifier, "Fake Account")));
    }

    public Task<Result<Unit, ProviderError>> DisconnectAsync(string accountIdentifier, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult<Result<Unit, ProviderError>>(new Ok<Unit, ProviderError>(Unit.Instance));
    }

    public Task<Result<ProviderDriveInfo, ProviderError>> GetDriveInfoAsync(string accountIdentifier, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        Result<ProviderDriveInfo, ProviderError> result = scriptedFailures.TryDequeue(out var failure)
            ? new Fail<ProviderDriveInfo, ProviderError>(failure)
            : new Ok<ProviderDriveInfo, ProviderError>(DriveInfo);

        return Task.FromResult(result);
    }

    public Task<Result<IReadOnlyList<ProviderItem>, ProviderError>> ListChildrenAsync(string accountIdentifier, RemoteItemId parent, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        Result<IReadOnlyList<ProviderItem>, ProviderError> result = scriptedFailures.TryDequeue(out var failure)
            ? new Fail<IReadOnlyList<ProviderItem>, ProviderError>(failure)
            : new Ok<IReadOnlyList<ProviderItem>, ProviderError>(children.TryGetValue(parent, out var list) ? list.ToList() : []);

        return Task.FromResult(result);
    }

    /// <inheritdoc/>
    /// <remarks>Consumes the next scripted failure first, then looks through the children added with <see cref="AddChild"/>, starting at <see cref="DefaultRoot"/>.</remarks>
    public Task<Result<Option<RelativePath>, ProviderError>> GetFolderPathAsync(string accountIdentifier, RemoteItemId folder, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (scriptedFailures.TryDequeue(out var failure)) return Task.FromResult<Result<Option<RelativePath>, ProviderError>>(new Fail<Option<RelativePath>, ProviderError>(failure));

        var reachable = new List<RemoteItemId> { DefaultRoot };
        for (var index = 0; index < reachable.Count; index++)
        {
            foreach (var child in children.GetValueOrDefault(reachable[index], []).Where(item => item.ItemType == ItemType.Folder))
            {
                if (child.RemoteItemId == folder) return Task.FromResult<Result<Option<RelativePath>, ProviderError>>(new Ok<Option<RelativePath>, ProviderError>(Option.Some(child.Path)));
                if (!reachable.Contains(child.RemoteItemId)) reachable.Add(child.RemoteItemId);
            }
        }

        return Task.FromResult<Result<Option<RelativePath>, ProviderError>>(new Ok<Option<RelativePath>, ProviderError>(Option.None<RelativePath>()));
    }

    /// <inheritdoc/>
    /// <remarks>Consumes the next scripted failure first, then looks through <see cref="Files"/> and the children added with <see cref="AddChild"/>.</remarks>
    public Task<Result<Option<ProviderItem>, ProviderError>> GetFileAsync(string accountIdentifier, RemoteItemId file, CancellationToken cancellationToken)
        => FileWhereAsync(item => item.RemoteItemId == file, cancellationToken);

    /// <inheritdoc/>
    /// <remarks>As <see cref="GetFileAsync"/>.</remarks>
    public Task<Result<Option<ProviderItem>, ProviderError>> FindFileAsync(string accountIdentifier, RelativePath path, CancellationToken cancellationToken)
        => FileWhereAsync(item => item.Path == path, cancellationToken);

    private Task<Result<Option<ProviderItem>, ProviderError>> FileWhereAsync(Func<ProviderItem, bool> matches, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (scriptedFailures.TryDequeue(out var failure)) return Task.FromResult<Result<Option<ProviderItem>, ProviderError>>(new Fail<Option<ProviderItem>, ProviderError>(failure));

        var found = Files.Concat(children.Values.SelectMany(items => items)).FirstOrDefault(item => item.ItemType == ItemType.File && matches(item));

        return Task.FromResult<Result<Option<ProviderItem>, ProviderError>>(new Ok<Option<ProviderItem>, ProviderError>(Option.FromNullable(found).Map(Hashed)));
    }

    public Task<Result<ProviderSnapshotPage, ProviderError>> GetSnapshotAsync(string accountIdentifier, RemoteItemId root, string? resumeToken, CancellationToken cancellationToken)
    {
        BeforePage?.Invoke(PagesServed + 1);
        cancellationToken.ThrowIfCancellationRequested();

        if (failingRoots.TryGetValue(root, out var rootFailure)) return Task.FromResult<Result<ProviderSnapshotPage, ProviderError>>(new Fail<ProviderSnapshotPage, ProviderError>(rootFailure));

        if (scriptedFailures.TryDequeue(out var failure)) return Task.FromResult<Result<ProviderSnapshotPage, ProviderError>>(new Fail<ProviderSnapshotPage, ProviderError>(failure));

        var source = sources.GetValueOrDefault(root) ?? ItemSource.FromList([]);
        var offset = resumeToken is null ? 0 : int.Parse(resumeToken);
        var page = Enumerable.Range(offset, Math.Min(pageSize, Math.Max(0, source.Count - offset))).Select(source.At).Select(Hashed).ToList();
        var next = offset + page.Count;
        var last = next >= source.Count;
        PagesServed++;
        ItemsServed += page.Count;
        ResumeTokensSeen.Add(resumeToken);
        AccountsSeen.Add(accountIdentifier);
        var token = last ? new DeltaToken(NextListingToken(root)) : (DeltaToken?)null;

        return Task.FromResult<Result<ProviderSnapshotPage, ProviderError>>(new Ok<ProviderSnapshotPage, ProviderError>(new ProviderSnapshotPage(page, last ? null : next.ToString(), token, source.Count)));
    }

    public Task<Result<ProviderDeltaPage, ProviderError>> GetDeltasAsync(string accountIdentifier, RemoteItemId root, DeltaToken token, string? resumeToken, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (scriptedFailures.TryDequeue(out var failure)) return Task.FromResult<Result<ProviderDeltaPage, ProviderError>>(new Fail<ProviderDeltaPage, ProviderError>(failure));

        if (expiredTokens.Contains(token)) return Task.FromResult<Result<ProviderDeltaPage, ProviderError>>(new Fail<ProviderDeltaPage, ProviderError>(new InvalidDeltaToken($"token {token.Value} expired")));

        var scripted = changes.GetValueOrDefault(root) ?? [];
        var offset = resumeToken is null ? 0 : int.Parse(resumeToken);
        var page = scripted.Skip(offset).Take(pageSize).Select(change => change.Item is { } item ? change with { Item = Hashed(item) } : change).ToList();
        var next = offset + page.Count;
        var last = next >= scripted.Count;
        var newToken = last ? new DeltaToken($"delta-{root.Value}-{++tokensIssued}") : (DeltaToken?)null;

        return Task.FromResult<Result<ProviderDeltaPage, ProviderError>>(new Ok<ProviderDeltaPage, ProviderError>(new ProviderDeltaPage(page, last ? null : next.ToString(), newToken)));
    }

    public Task<Result<Stream, ProviderError>> DownloadAsync(string accountIdentifier, RemoteItemId itemId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        Result<Stream, ProviderError> result = TransientDownloads.Contains(itemId)
            ? new Fail<Stream, ProviderError>(new Transient($"Try again for {itemId.Value}"))
            : Contents.TryGetValue(itemId, out var bytes)
                ? new Ok<Stream, ProviderError>(new MemoryStream(bytes))
                : ServeGeneratedContent && itemId.Value.StartsWith(GeneratedIdPrefix, StringComparison.Ordinal)
                    ? new Ok<Stream, ProviderError>(new MemoryStream(Encoding.UTF8.GetBytes(itemId.Value)))
                    : new Fail<Stream, ProviderError>(new Permanent($"No content for {itemId.Value}"));

        return Task.FromResult(result);
    }

    public async Task<Result<ProviderItem, ProviderError>> UploadAsync(string accountIdentifier, UploadRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var copy = new MemoryStream();
        await request.Content.CopyToAsync(copy, cancellationToken);
        Uploads.Add((request.Path, copy.ToArray(), request.ModifiedUtc));

        var uploaded = new ProviderItem(new RemoteItemId($"uploaded-{request.Path.Value}"), request.Path, ItemType.File, copy.Length, request.ModifiedUtc) { ContentHash = Option.Some(QuickXorHash.Compute(copy.ToArray()).Value) };

        return new Ok<ProviderItem, ProviderError>(uploaded);
    }

    /// <inheritdoc/>
    /// <remarks>Consumes the next scripted failure first. The id is <c>folder-</c> followed by the path; nothing is added to the listed tree.</remarks>
    public Task<Result<RemoteItemId, ProviderError>> CreateFolderAsync(string accountIdentifier, RelativePath path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (scriptedFailures.TryDequeue(out var failure)) return Task.FromResult<Result<RemoteItemId, ProviderError>>(new Fail<RemoteItemId, ProviderError>(failure));

        if (!CreatedFolders.TryGetValue(path, out var folder)) CreatedFolders[path] = folder = new RemoteItemId($"folder-{path.Value}");

        return Task.FromResult<Result<RemoteItemId, ProviderError>>(new Ok<RemoteItemId, ProviderError>(folder));
    }

    public Task<Result<Unit, ProviderError>> RenameAsync(string accountIdentifier, RemoteItemId itemId, RelativePath path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Renames.Add((itemId, path));

        return Task.FromResult<Result<Unit, ProviderError>>(new Ok<Unit, ProviderError>(Unit.Instance));
    }

    public Task<Result<Unit, ProviderError>> DeleteAsync(string accountIdentifier, RemoteItemId itemId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Deletes.Add(itemId);

        return Task.FromResult<Result<Unit, ProviderError>>(new Ok<Unit, ProviderError>(Unit.Instance));
    }

    // A listed file carries the hash of the content set for it in Contents, as OneDrive reports the hash of what it holds.
    private ProviderItem Hashed(ProviderItem item)
        => item.ItemType == ItemType.File && item.ContentHash is Option<string>.None && Contents.TryGetValue(item.RemoteItemId, out var bytes)
            ? item with { ContentHash = Option.Some(QuickXorHash.Compute(bytes).Value) }
            : item;

    private string NextListingToken(RemoteItemId root)
    {
        var count = listingsCompleted.GetValueOrDefault(root);
        listingsCompleted[root] = count + 1;

        return count == 0 ? $"delta-{root.Value}" : $"delta-{root.Value}-relisted-{count}";
    }

    private sealed class ItemSource(int count, Func<int, ProviderItem> at)
    {
        private readonly List<ProviderItem>? list;

        private ItemSource(List<ProviderItem> list)
            : this(0, index => list[index]) => this.list = list;

        public int Count => list?.Count ?? count;

        public Func<int, ProviderItem> At => at;

        public static ItemSource FromList(List<ProviderItem> list) => new(list);

        public void Add(ProviderItem item) => list!.Add(item);
    }
}
