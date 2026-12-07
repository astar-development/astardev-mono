using System.Buffers;
using System.Net;
using System.Net.Http.Headers;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.OneDrive;

/// <summary>Moves content and changes one drive item at a time through Graph: download, upload, folder creation, rename and delete.</summary>
/// <param name="graph">Authorised client whose base address is the Graph root, such as <c>https://graph.microsoft.com/v1.0/</c>.</param>
/// <param name="uploads">Client for the pre-authenticated upload session URLs, which must not carry the bearer token.</param>
/// <param name="stallTimeout">How long a chunk upload or a download read may go with no bytes moved before it fails as <see cref="Transient"/>.</param>
/// <param name="chunkSize">Bytes per upload session request. Graph needs a multiple of 320 KiB.</param>
/// <param name="metrics">Counts downloads and uploads; <see langword="null"/> counts nothing.</param>
internal sealed class ItemTransfer(HttpClient graph, HttpClient uploads, TimeSpan stallTimeout, int chunkSize = ItemTransfer.DefaultChunkSize, ProviderMetrics? metrics = null)
{
    /// <summary>Files up to this many bytes go in a single request; larger ones use an upload session.</summary>
    public const int SimpleUploadLimit = 4 * 1024 * 1024;

    /// <summary>Bytes per upload session request: 32 times 320 KiB, as Graph requires a multiple of 320 KiB.</summary>
    public const int DefaultChunkSize = 10 * 1024 * 1024;

    private const string RootParent = "/drive/root";
    private const string ReplaceExisting = "replace";
    private const string FailOnExisting = "fail";
    private const string UndescribedUpload = "Graph did not describe the uploaded item.";
    private const string TimedOutMessage = "The request timed out or stopped moving data.";

    /// <summary>How long a chunk upload or a download read may go with no bytes moved; fixed for the life of this instance, as given when it was created.</summary>
    public TimeSpan StallTimeout => stallTimeout;

    /// <summary>Opens the content of one item.</summary>
    /// <returns>The content stream, which the caller disposes and whose asynchronous reads throw <see cref="IOException"/> when no bytes arrive within the stall timeout, or the <see cref="ProviderError"/> met; a timeout before the headers arrive is <see cref="Transient"/>. Cancellation propagates
    /// as <see cref="OperationCanceledException"/>.</returns>
    public Task<Result<Stream, ProviderError>> DownloadAsync(RemoteItemId itemId, CancellationToken cancellationToken)
        => GuardAsync(token => OpenAsync(itemId, token), cancellationToken);

    /// <summary>Uploads one file in a single request when it is small, otherwise through an upload session, then makes the remote modified time match.</summary>
    /// <returns>The uploaded item as Graph describes it after the last request, so its size and modified time are those the next delta reports, or the <see cref="ProviderError"/> met;
    /// a request timeout, or a chunk that moves no bytes within the stall timeout, is <see cref="Transient"/>. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public Task<Result<ProviderItem, ProviderError>> UploadAsync(UploadRequest request, CancellationToken cancellationToken)
        => GuardAsync(token => request.Content.Length <= SimpleUploadLimit ? PutAsync(request, token) : PutInChunksAsync(request, token), cancellationToken);

    /// <summary>Gives an item a new name and parent folder.</summary>
    /// <remarks>
    /// Graph cannot move an item into a folder it does not have, as after a local folder move, and answers 400 or 404. Then each folder above the
    /// new path is created, or reused when it exists, and the rename is sent once more.
    /// </remarks>
    /// <returns>Success, or the <see cref="ProviderError"/> met. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public Task<Result<Unit, ProviderError>> RenameAsync(RemoteItemId itemId, RelativePath path, CancellationToken cancellationToken)
        => GuardAsync(token => MoveAsync(itemId, path, token), cancellationToken);

    /// <summary>Creates a folder at a path, asking Graph to fail rather than rename on a clash, and reuses the folder already there when Graph reports one.</summary>
    /// <returns>The folder's id, new or existing; <see cref="Permanent"/> when a file holds the name or the parent folder is missing; or the other <see cref="ProviderError"/> met. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public Task<Result<RemoteItemId, ProviderError>> CreateFolderAsync(RelativePath path, CancellationToken cancellationToken)
        => GuardAsync(token => MakeFolderAsync(path, token), cancellationToken);

    /// <summary>Deletes an item.</summary>
    /// <returns>Success, also when Graph answers 404 because the item is already gone, or the <see cref="ProviderError"/> met. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public Task<Result<Unit, ProviderError>> DeleteAsync(RemoteItemId itemId, CancellationToken cancellationToken)
        => GuardAsync(token => RemoveAsync(itemId, token), cancellationToken);

    private static string ItemUrl(RemoteItemId itemId) => $"me/drive/items/{Uri.EscapeDataString(itemId.Value)}";

    private static string PathUrl(RelativePath path) => $"me/drive/root:/{string.Join('/', path.Value.Split('/').Select(Uri.EscapeDataString))}";

    private static string ChildrenUrl(RelativePath path)
    {
        var slash = path.Value.LastIndexOf('/');

        return slash < 0 ? "me/drive/root/children" : $"{PathUrl(new RelativePath(path.Value[..slash]))}:/children";
    }

    private static string NameOf(RelativePath path) => path.Value[(path.Value.LastIndexOf('/') + 1)..];

    private static string ParentOf(RelativePath path)
    {
        var slash = path.Value.LastIndexOf('/');

        return slash < 0 ? RootParent : $"{RootParent}:/{path.Value[..slash]}";
    }

    private static Result<Unit, ProviderError> Done() => new Ok<Unit, ProviderError>(Unit.Instance);

    private static async Task<Result<T, ProviderError>> GuardAsync<T>(Func<CancellationToken, Task<Result<T, ProviderError>>> operation, CancellationToken cancellationToken)
    {
        var outcome = await TimeoutGuard.UnlessTimedOutAsync(Try.RunAsync(operation, cancellationToken), cancellationToken).ConfigureAwait(false);

        return outcome switch
        {
            Option<Exceptional<Result<T, ProviderError>>>.Some some => Unwrapped(some.Value),
            _ => new Fail<T, ProviderError>(new Transient(TimedOutMessage))
        };
    }

    private static Result<T, ProviderError> Unwrapped<T>(Exceptional<Result<T, ProviderError>> outcome) => outcome switch
    {
        Success<Result<T, ProviderError>> success => success.Value,
        Failure<Result<T, ProviderError>> failure => new Fail<T, ProviderError>(AuthenticationErrors.From(failure.Exception)),
        _ => throw new InvalidOperationException("Unexpected exceptional type.")
    };

    private async Task<Result<Stream, ProviderError>> OpenAsync(RemoteItemId itemId, CancellationToken cancellationToken)
    {
        metrics?.CountDownload();
        var response = await graph.GetAsync($"{ItemUrl(itemId)}/content", HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);

        if (response.IsSuccessStatusCode) return new Ok<Stream, ProviderError>(new IdleTimeoutStream(await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false), stallTimeout));

        using (response) return new Fail<Stream, ProviderError>(GraphErrors.From(response));
    }

    private async Task<Result<ProviderItem, ProviderError>> PutAsync(UploadRequest request, CancellationToken cancellationToken)
    {
        metrics?.CountUpload();
        using var content = new StreamContent(request.Content);
        using var response = await graph.PutAsync($"{PathUrl(request.Path)}:/content?@microsoft.graph.conflictBehavior={ReplaceExisting}", content, cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode) return new Fail<ProviderItem, ProviderError>(GraphErrors.From(response));

        var created = await response.Content.ReadFromJsonAsync<GraphDriveItem>(GraphJson.Options, cancellationToken).ConfigureAwait(false);

        return created is null
            ? new Fail<ProviderItem, ProviderError>(new Permanent(UndescribedUpload))
            : await StampAsync(new RemoteItemId(created.Id), request, cancellationToken).ConfigureAwait(false);
    }

    // Setting the modified time changes the item again, so only the answer to this request describes it as the next delta will.
    private async Task<Result<ProviderItem, ProviderError>> StampAsync(RemoteItemId itemId, UploadRequest upload, CancellationToken cancellationToken)
    {
        var body = new { fileSystemInfo = new { lastModifiedDateTime = upload.ModifiedUtc } };
        using var request = new HttpRequestMessage(HttpMethod.Patch, ItemUrl(itemId)) { Content = JsonContent.Create(body, options: GraphJson.Options) };
        using var response = await graph.SendAsync(request, cancellationToken).ConfigureAwait(false);

        return await UploadedAsync(response, upload.Path, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<Result<ProviderItem, ProviderError>> UploadedAsync(HttpResponseMessage response, RelativePath path, CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode) return new Fail<ProviderItem, ProviderError>(GraphErrors.From(response));

        var item = await response.Content.ReadFromJsonAsync<GraphDriveItem>(GraphJson.Options, cancellationToken).ConfigureAwait(false);

        return item?.Id is null
            ? new Fail<ProviderItem, ProviderError>(new Permanent(UndescribedUpload))
            : new Ok<ProviderItem, ProviderError>(DriveItemMapping.ToProviderItem(item, path.Value));
    }

    private async Task<Result<ProviderItem, ProviderError>> PutInChunksAsync(UploadRequest request, CancellationToken cancellationToken)
    {
        metrics?.CountUpload();
        var item = new Dictionary<string, object>
        {
            ["@microsoft.graph.conflictBehavior"] = ReplaceExisting,
            ["fileSystemInfo"] = new { lastModifiedDateTime = request.ModifiedUtc }
        };
        using var response = await graph.PostAsJsonAsync($"{PathUrl(request.Path)}:/createUploadSession", new { item }, GraphJson.Options, cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode) return new Fail<ProviderItem, ProviderError>(GraphErrors.From(response));

        var session = await response.Content.ReadFromJsonAsync<GraphUploadSession>(GraphJson.Options, cancellationToken).ConfigureAwait(false);

        return session is null
            ? new Fail<ProviderItem, ProviderError>(new Permanent("Graph did not open an upload session."))
            : await SendChunksAsync(session.UploadUrl, request, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<ProviderItem, ProviderError>> SendChunksAsync(string uploadUrl, UploadRequest request, CancellationToken cancellationToken)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(chunkSize);

        try
        {
            return await SendChunksAsync(uploadUrl, request, buffer, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    // Only the response to the last chunk describes the finished item.
    private async Task<Result<ProviderItem, ProviderError>> SendChunksAsync(string uploadUrl, UploadRequest request, byte[] buffer, CancellationToken cancellationToken)
    {
        var content = request.Content;
        var total = content.Length;

        for (long offset = 0; offset < total;)
        {
            var read = await content.ReadAtLeastAsync(buffer.AsMemory(0, chunkSize), (int)Math.Min(chunkSize, total - offset), false, cancellationToken).ConfigureAwait(false);
            if (read == 0) return new Fail<ProviderItem, ProviderError>(new Permanent("The file ended before its announced length."));

            using var response = await PutChunkAsync(uploadUrl, buffer.AsMemory(0, read), offset, total, cancellationToken).ConfigureAwait(false);
            offset += read;
            if (!response.IsSuccessStatusCode || offset >= total) return await UploadedAsync(response, request.Path, cancellationToken).ConfigureAwait(false);
        }

        return new Fail<ProviderItem, ProviderError>(new Permanent(UndescribedUpload));
    }

    private async Task<HttpResponseMessage> PutChunkAsync(string uploadUrl, ReadOnlyMemory<byte> bytes, long offset, long total, CancellationToken cancellationToken)
    {
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        stall.CancelAfter(stallTimeout);
        using var chunk = new ChunkContent(bytes, () => stall.CancelAfter(stallTimeout));
        chunk.Headers.ContentRange = new ContentRangeHeaderValue(offset, offset + bytes.Length - 1, total);

        return await uploads.PutAsync(uploadUrl, chunk, stall.Token).ConfigureAwait(false);
    }

    private async Task<Result<RemoteItemId, ProviderError>> MakeFolderAsync(RelativePath path, CancellationToken cancellationToken)
    {
        var folder = new Dictionary<string, object>
        {
            ["name"] = NameOf(path),
            ["folder"] = new { },
            ["@microsoft.graph.conflictBehavior"] = FailOnExisting
        };
        using var response = await graph.PostAsJsonAsync(ChildrenUrl(path), folder, GraphJson.Options, cancellationToken).ConfigureAwait(false);

        return response.StatusCode == HttpStatusCode.Conflict
            ? await FindFolderAsync(path, cancellationToken).ConfigureAwait(false)
            : await FolderIdOfAsync(response, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<RemoteItemId, ProviderError>> FindFolderAsync(RelativePath path, CancellationToken cancellationToken)
    {
        using var response = await graph.GetAsync(PathUrl(path), cancellationToken).ConfigureAwait(false);

        return await FolderIdOfAsync(response, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<Result<RemoteItemId, ProviderError>> FolderIdOfAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode) return new Fail<RemoteItemId, ProviderError>(GraphErrors.From(response));

        var item = await response.Content.ReadFromJsonAsync<GraphDriveItem>(GraphJson.Options, cancellationToken).ConfigureAwait(false);

        return item switch
        {
            null => new Fail<RemoteItemId, ProviderError>(new Permanent("Graph did not describe the folder.")),
            { Folder: null } => new Fail<RemoteItemId, ProviderError>(new Permanent("A file already has the folder's name.")),
            { } folder => new Ok<RemoteItemId, ProviderError>(new RemoteItemId(folder.Id))
        };
    }

    private async Task<Result<Unit, ProviderError>> MoveAsync(RemoteItemId itemId, RelativePath path, CancellationToken cancellationToken)
    {
        var body = new { name = NameOf(path), parentReference = new { path = ParentOf(path) } };
        using (var request = new HttpRequestMessage(HttpMethod.Patch, ItemUrl(itemId)) { Content = JsonContent.Create(body, options: GraphJson.Options) })
        using (var response = await graph.SendAsync(request, cancellationToken).ConfigureAwait(false))
        {
            if (response.IsSuccessStatusCode) return Done();
            if (response.StatusCode is not (HttpStatusCode.BadRequest or HttpStatusCode.NotFound) || !path.Value.Contains('/')) return new Fail<Unit, ProviderError>(GraphErrors.From(response));
        }

        var segments = path.Value.Split('/');
        for (var depth = 1; depth < segments.Length; depth++)
        {
            if (await MakeFolderAsync(new RelativePath(string.Join('/', segments[..depth])), cancellationToken).ConfigureAwait(false) is Fail<RemoteItemId, ProviderError> fail)
                return new Fail<Unit, ProviderError>(fail.Error);
        }

        return await PatchAsync(ItemUrl(itemId), body, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<Unit, ProviderError>> PatchAsync(string url, object body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Patch, url) { Content = JsonContent.Create(body, options: GraphJson.Options) };
        using var response = await graph.SendAsync(request, cancellationToken).ConfigureAwait(false);

        return response.IsSuccessStatusCode ? Done() : new Fail<Unit, ProviderError>(GraphErrors.From(response));
    }

    private async Task<Result<Unit, ProviderError>> RemoveAsync(RemoteItemId itemId, CancellationToken cancellationToken)
    {
        using var response = await graph.DeleteAsync(ItemUrl(itemId), cancellationToken).ConfigureAwait(false);

        return response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.NotFound ? Done() : new Fail<Unit, ProviderError>(GraphErrors.From(response));
    }
}
