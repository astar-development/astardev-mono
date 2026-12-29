using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon.TestsUnit;

internal sealed class StubCloudProvider : ICloudProvider
{
    public IReadOnlyList<ProviderFeature> Features { get; init; } = [ProviderFeature.SelectiveSync, ProviderFeature.DeltaSync];

    public Result<ProviderAccount, ProviderError> ConnectResult { get; init; } = new Ok<ProviderAccount, ProviderError>(new ProviderAccount("id", "Ada"));

    public Result<ProviderSnapshotPage, ProviderError> SnapshotResult { get; init; } = new Ok<ProviderSnapshotPage, ProviderError>(new ProviderSnapshotPage([]));

    public Result<ProviderAccount, ProviderError> ReconnectResult { get; init; } = new Ok<ProviderAccount, ProviderError>(new ProviderAccount("id", "Ada"));

    public Result<Unit, ProviderError> DisconnectResult { get; init; } = new Ok<Unit, ProviderError>(Unit.Instance);

    public Result<IReadOnlyList<ProviderItem>, ProviderError> ChildrenResult { get; init; } = new Ok<IReadOnlyList<ProviderItem>, ProviderError>([]);

    public Func<RemoteItemId, Result<IReadOnlyList<ProviderItem>, ProviderError>>? ChildrenByParent { get; init; }

    public Result<ProviderDeltaPage, ProviderError> DeltaResult { get; init; } = new Ok<ProviderDeltaPage, ProviderError>(new ProviderDeltaPage([]));

    public Result<ProviderDriveInfo, ProviderError> DriveInfoResult { get; init; } = new Ok<ProviderDriveInfo, ProviderError>(new ProviderDriveInfo(0, 0, 0, Option.None<long>()));

    public Result<RemoteItemId, ProviderError> CreateFolderResult { get; init; } = new Ok<RemoteItemId, ProviderError>(new RemoteItemId("created"));

    public List<(string Account, RelativePath Path)> CreatedFolders { get; } = [];

    public int DeltaCalls { get; private set; }

    public Task? SnapshotGate { get; init; }

    public List<string?> ResumeTokens { get; } = [];

    public List<string> AccountsCalled { get; } = [];

    public List<RemoteItemId> Roots { get; } = [];

    public List<RemoteItemId> Parents { get; } = [];

    public List<string> Reconnected { get; } = [];

    public List<string> Disconnected { get; } = [];

    public Task<Result<ProviderAccount, ProviderError>> ConnectAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult(ConnectResult);
    }

    public Task<Result<ProviderAccount, ProviderError>> ReconnectAsync(string accountIdentifier, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Reconnected.Add(accountIdentifier);

        return Task.FromResult(ReconnectResult);
    }

    public Task<Result<Unit, ProviderError>> DisconnectAsync(string accountIdentifier, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Disconnected.Add(accountIdentifier);

        return Task.FromResult(DisconnectResult);
    }

    public Task<Result<ProviderSnapshotPage, ProviderError>> GetSnapshotAsync(string accountIdentifier, RemoteItemId root, string? resumeToken, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        AccountsCalled.Add(accountIdentifier);
        Roots.Add(root);
        ResumeTokens.Add(resumeToken);

        return SnapshotGate is null ? Task.FromResult(SnapshotResult) : SnapshotGate.ContinueWith(_ => SnapshotResult, TaskScheduler.Default);
    }

    public Task<Result<ProviderDeltaPage, ProviderError>> GetDeltasAsync(string accountIdentifier, RemoteItemId root, DeltaToken token, string? resumeToken, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        AccountsCalled.Add(accountIdentifier);
        DeltaCalls++;

        return Task.FromResult(DeltaResult);
    }

    public Task<Result<IReadOnlyList<ProviderItem>, ProviderError>> ListChildrenAsync(string accountIdentifier, RemoteItemId parent, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        AccountsCalled.Add(accountIdentifier);
        Parents.Add(parent);

        return Task.FromResult(ChildrenByParent?.Invoke(parent) ?? ChildrenResult);
    }

    public Task<Result<Option<RelativePath>, ProviderError>> GetFolderPathAsync(string accountIdentifier, RemoteItemId folder, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        AccountsCalled.Add(accountIdentifier);
        var pending = new Queue<RemoteItemId>([new RemoteItemId("root")]);
        var visited = new HashSet<RemoteItemId>();
        while (pending.TryDequeue(out var parent))
        {
            if (!visited.Add(parent)) continue;
            if ((ChildrenByParent?.Invoke(parent) ?? ChildrenResult) is not Ok<IReadOnlyList<ProviderItem>, ProviderError> listed) return Task.FromResult<Result<Option<RelativePath>, ProviderError>>(new Fail<Option<RelativePath>, ProviderError>(new Permanent("unlisted")));
            var folders = listed.Value.Where(item => item.ItemType == ItemType.Folder).ToList();
            if (folders.FirstOrDefault(item => item.RemoteItemId == folder) is { } found) return Task.FromResult<Result<Option<RelativePath>, ProviderError>>(new Ok<Option<RelativePath>, ProviderError>(Option.Some(found.Path)));
            foreach (var child in folders) pending.Enqueue(child.RemoteItemId);
        }

        return Task.FromResult<Result<Option<RelativePath>, ProviderError>>(new Ok<Option<RelativePath>, ProviderError>(Option.None<RelativePath>()));
    }

    public Task<Result<Option<ProviderItem>, ProviderError>> GetFileAsync(string accountIdentifier, RemoteItemId file, CancellationToken cancellationToken)
        => FileWhereAsync(item => item.RemoteItemId == file, cancellationToken);

    public Task<Result<Option<ProviderItem>, ProviderError>> FindFileAsync(string accountIdentifier, RelativePath path, CancellationToken cancellationToken)
        => FileWhereAsync(item => item.Path == path, cancellationToken);

    private Task<Result<Option<ProviderItem>, ProviderError>> FileWhereAsync(Func<ProviderItem, bool> matches, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult((ChildrenByParent?.Invoke(new RemoteItemId("root")) ?? ChildrenResult).Map(items => Option.FromNullable(items.FirstOrDefault(item => item.ItemType == ItemType.File && matches(item)))));
    }

    public Task<Result<Stream, ProviderError>> DownloadAsync(string accountIdentifier, RemoteItemId itemId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult<Result<Stream, ProviderError>>(new Ok<Stream, ProviderError>(new MemoryStream()));
    }

    public Task<Result<ProviderItem, ProviderError>> UploadAsync(string accountIdentifier, UploadRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult<Result<ProviderItem, ProviderError>>(new Ok<ProviderItem, ProviderError>(new ProviderItem(new RemoteItemId(request.Path.Value), request.Path, ItemType.File, request.Content.Length, request.ModifiedUtc)));
    }

    public Task<Result<RemoteItemId, ProviderError>> CreateFolderAsync(string accountIdentifier, RelativePath path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CreatedFolders.Add((accountIdentifier, path));

        return Task.FromResult(CreateFolderResult);
    }

    public Task<Result<Unit, ProviderError>> RenameAsync(string accountIdentifier, RemoteItemId itemId, RelativePath path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult<Result<Unit, ProviderError>>(new Ok<Unit, ProviderError>(Unit.Instance));
    }

    public Task<Result<ProviderDriveInfo, ProviderError>> GetDriveInfoAsync(string accountIdentifier, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        AccountsCalled.Add(accountIdentifier);

        return Task.FromResult(DriveInfoResult);
    }

    public Task<Result<Unit, ProviderError>> DeleteAsync(string accountIdentifier, RemoteItemId itemId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult<Result<Unit, ProviderError>>(new Ok<Unit, ProviderError>(Unit.Instance));
    }

    public static ProviderItem Folder(string id, string path) => new(new RemoteItemId(id), new RelativePath(path), ItemType.Folder, 0, DateTimeOffset.UnixEpoch);

    public static ProviderItem Item(string id) => new(new RemoteItemId(id), new RelativePath(id), ItemType.File, 1, DateTimeOffset.UnixEpoch);
}
