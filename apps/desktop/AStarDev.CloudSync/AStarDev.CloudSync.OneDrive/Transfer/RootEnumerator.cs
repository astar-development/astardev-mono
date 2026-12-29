using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.OneDrive;

/// <summary>Lists the children of a drive folder, or the changes since a delta link, through Graph.</summary>
/// <param name="client">Authorised client whose base address is the Graph root, such as <c>https://graph.microsoft.com/v1.0/</c>.</param>
/// <param name="telemetry">Receives a span and a request count per page.</param>
internal sealed class RootEnumerator(HttpClient client, OneDriveTelemetry telemetry)
{
    private const string PageSizeQuery = "$top=1000";

    private readonly PathResolver resolver = new(client, telemetry);

    /// <summary>Fetches one page of the whole tree under a remote root through Graph's delta endpoint, which lists every descendant flat, asking for 1000 items a page. Paths are built from parent ids and are relative to the drive root, so a scope folder stays in them; <paramref name="root"/>
    /// itself and items outside it are left out. The resume token is Graph's next link, used as the request URL.</summary>
    /// <returns>The page, with the final page carrying Graph's delta link as the delta token, or the <see cref="ProviderError"/> met. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public async Task<Result<ProviderSnapshotPage, ProviderError>> GetSnapshotAsync(RemoteItemId root, string? resumeToken, CancellationToken cancellationToken)
        => await ResolvePageAsync<ProviderSnapshotPage>(
            resumeToken ?? $"me/drive/items/{Uri.EscapeDataString(root.Value)}/delta?{PageSizeQuery}",
            paths => page => DeltaMapping.ToSnapshotPage(root, page, paths),
            root,
            cancellationToken).ConfigureAwait(false);

    /// <summary>Fetches one page of changes. Graph's delta links and next links are absolute URLs, so the delta token and resume token are used as the request URL.</summary>
    /// <returns>The page, or the <see cref="ProviderError"/> met; a 410 is <see cref="InvalidDeltaToken"/>. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public async Task<Result<ProviderDeltaPage, ProviderError>> GetDeltasAsync(RemoteItemId root, DeltaToken token, string? resumeToken, CancellationToken cancellationToken)
        => await ResolvePageAsync<ProviderDeltaPage>(
            CountDelta(resumeToken ?? token.Value),
            paths => page => DeltaMapping.ToDeltaPage(page, paths),
            root,
            cancellationToken).ConfigureAwait(false);

    private async Task<Result<T, ProviderError>> ResolvePageAsync<T>(
        string url,
        Func<IReadOnlyDictionary<string, string>, Func<GraphChildrenPage, T>> map,
        RemoteItemId root,
        CancellationToken cancellationToken)
        => await GetPageAsync(url, cancellationToken).ConfigureAwait(false) switch
        {
            Ok<GraphChildrenPage, ProviderError> ok => await resolver.ResolveAsync(root, ok.Value.Value ?? [], cancellationToken).ConfigureAwait(false) switch
            {
                Ok<IReadOnlyDictionary<string, string>, ProviderError> paths => new Ok<T, ProviderError>(map(paths.Value)(ok.Value)),
                Fail<IReadOnlyDictionary<string, string>, ProviderError> fail => new Fail<T, ProviderError>(fail.Error),
                _ => throw new InvalidOperationException("Unexpected result type.")
            },
            Fail<GraphChildrenPage, ProviderError> fail => new Fail<T, ProviderError>(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    private string CountDelta(string url)
    {
        telemetry.Provider.CountDelta();

        return url;
    }

    /// <summary>Fetches every page of children of one folder, asking Graph for 1000 items a page instead of its default 200; each next link already carries the page size.</summary>
    /// <returns>All children, or the first <see cref="ProviderError"/> met; items from earlier pages are dropped on failure. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public Task<Result<IReadOnlyList<ProviderItem>, ProviderError>> ListChildrenAsync(RemoteItemId parent, CancellationToken cancellationToken)
        => CollectAsync($"me/drive/items/{Uri.EscapeDataString(parent.Value)}/children?{PageSizeQuery}", cancellationToken);

    /// <summary>Finds a folder's path from the drive root, reading it afresh so a folder moved since an earlier page is placed where it is now.</summary>
    /// <returns>As <see cref="PathResolver.FindFolderAsync"/>. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public Task<Result<Option<RelativePath>, ProviderError>> GetFolderPathAsync(RemoteItemId folder, CancellationToken cancellationToken)
        => resolver.FindFolderAsync(folder, cancellationToken);

    /// <summary>Reads one file by id.</summary>
    /// <returns>As <see cref="PathResolver.FindFileAsync"/>. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public Task<Result<Option<ProviderItem>, ProviderError>> GetFileAsync(RemoteItemId file, CancellationToken cancellationToken)
        => resolver.FindFileAsync($"items/{Uri.EscapeDataString(file.Value)}", cancellationToken);

    /// <summary>Reads the file at a path.</summary>
    /// <returns>As <see cref="PathResolver.FindFileAsync"/>. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public Task<Result<Option<ProviderItem>, ProviderError>> FindFileAsync(RelativePath path, CancellationToken cancellationToken)
        => resolver.FindFileAsync($"root:/{string.Join('/', path.Value.Split('/').Select(Uri.EscapeDataString))}", cancellationToken);

    /// <summary>Reads the drive quota. Graph has no item count, so the estimate is none.</summary>
    /// <returns>The quota as drive info, or the <see cref="ProviderError"/> met. A drive without a quota reports zeros. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public async Task<Result<ProviderDriveInfo, ProviderError>> GetDriveInfoAsync(CancellationToken cancellationToken)
    {
        telemetry.RecordRequest();
        var outcome = await Try.RunAsync(FetchDriveAsync, cancellationToken).ConfigureAwait(false);
        var info = outcome switch
        {
            Success<Result<ProviderDriveInfo, ProviderError>> success => success.Value,
            Failure<Result<ProviderDriveInfo, ProviderError>> failure => new Fail<ProviderDriveInfo, ProviderError>(AuthenticationErrors.From(failure.Exception)),
            _ => throw new InvalidOperationException("Unexpected exceptional type.")
        };

        if (info is Fail<ProviderDriveInfo, ProviderError> failed) RecordFailure(failed.Error);

        return info;
    }

    private async Task<Result<ProviderDriveInfo, ProviderError>> FetchDriveAsync(CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync("me/drive?$select=quota", cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode) return new Fail<ProviderDriveInfo, ProviderError>(GraphErrors.From(response));

        var drive = await response.Content.ReadFromJsonAsync<GraphDrive>(GraphJson.Options, cancellationToken).ConfigureAwait(false);
        var quota = drive?.Quota ?? new GraphQuota(0, 0, 0);

        return new Ok<ProviderDriveInfo, ProviderError>(new ProviderDriveInfo(quota.Used, quota.Remaining, quota.Total, Option.None<long>()));
    }

    private async Task<Result<IReadOnlyList<ProviderItem>, ProviderError>> CollectAsync(string url, CancellationToken cancellationToken)
    {
        var items = new List<ProviderItem>();
        var next = Option.Some(url);

        while (next is Option<string>.Some current)
        {
            switch (await GetPageAsync(current.Value, cancellationToken).ConfigureAwait(false))
            {
                case Fail<GraphChildrenPage, ProviderError> fail:
                    return new Fail<IReadOnlyList<ProviderItem>, ProviderError>(fail.Error);
                case Ok<GraphChildrenPage, ProviderError> ok:
                    items.AddRange((ok.Value.Value ?? []).Select(DriveItemMapping.ToProviderItem));
                    next = Option.FromNullable(ok.Value.NextLink);
                    break;
            }
        }

        return new Ok<IReadOnlyList<ProviderItem>, ProviderError>(items);
    }

    private async Task<Result<GraphChildrenPage, ProviderError>> GetPageAsync(string url, CancellationToken cancellationToken)
    {
        using var span = telemetry.StartPage();
        telemetry.RecordRequest();
        var outcome = await Try.RunAsync(token => FetchAsync(url, token), cancellationToken).ConfigureAwait(false);
        var page = outcome switch
        {
            Success<Result<GraphChildrenPage, ProviderError>> success => success.Value,
            Failure<Result<GraphChildrenPage, ProviderError>> failure => new Fail<GraphChildrenPage, ProviderError>(AuthenticationErrors.From(failure.Exception)),
            _ => throw new InvalidOperationException("Unexpected exceptional type.")
        };

        if (page is Fail<GraphChildrenPage, ProviderError> failed) RecordFailure(failed.Error);

        return page;
    }

    private async Task<Result<GraphChildrenPage, ProviderError>> FetchAsync(string url, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(url, cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode) return new Fail<GraphChildrenPage, ProviderError>(GraphErrors.From(response));

        var page = await response.Content.ReadFromJsonAsync<GraphChildrenPage>(GraphJson.Options, cancellationToken).ConfigureAwait(false);

        return new Ok<GraphChildrenPage, ProviderError>(page ?? new GraphChildrenPage(null, null));
    }

    private void RecordFailure(ProviderError error)
    {
        telemetry.RecordFailure();
        if (error.Value is RateLimited) telemetry.RecordRateLimit();
    }
}
