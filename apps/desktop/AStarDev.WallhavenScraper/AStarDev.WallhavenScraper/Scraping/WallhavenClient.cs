using System.Net.Http.Json;
using AStarDev.FunctionalParadigm;
using AStarDev.WallhavenScraper.Configuration;

namespace AStarDev.WallhavenScraper.Scraping;

/// <summary>
/// The typed Wallhaven client: search pages and wallpaper tags from the JSON API, and image downloads. Key, rate limit, 429 retries and
/// attempt timeouts are the pipeline's handlers' job. A timeout becomes a failed result; only the caller's cancellation is thrown.
/// </summary>
/// <param name="http">The client built by the HTTP client factory with the Wallhaven handlers.</param>
internal sealed class WallhavenClient(HttpClient http)
{
    /// <summary>No whole-call timeout: a <c>Retry-After</c> wait may be long, so <see cref="WallhavenRateLimitingHandler"/> times each attempt instead.</summary>
    public static readonly TimeSpan Timeout = System.Threading.Timeout.InfiniteTimeSpan;

    /// <summary>The time an image body may take once its headers arrived; <see cref="HttpClient.Timeout"/> does not cover a streamed body.</summary>
    public static readonly TimeSpan ImageBodyTimeout = TimeSpan.FromMinutes(5);

    /// <summary>Reads one search page.</summary>
    /// <returns>The page; or a <see cref="ScraperError"/> when it cannot be fetched or read.</returns>
    public Task<Result<SearchPage, ScraperError>> GetPageAsync(Uri pageUrl, ApiKey apiKey, CancellationToken cancellationToken)
        => GetJsonAsync<SearchPage>(pageUrl, apiKey, cancellationToken);

    /// <summary>Reads a wallpaper's tags from <c>api/v1/w/{id}</c> under <paramref name="baseUrl"/>.</summary>
    /// <returns>The tags; or a <see cref="ScraperError"/> when they cannot be fetched or read.</returns>
    public async Task<Result<IReadOnlyList<WallhavenTag>, ScraperError>> GetTagsAsync(Uri baseUrl, WallpaperId wallpaperId, ApiKey apiKey, CancellationToken cancellationToken)
        => (await GetJsonAsync<WallpaperDetail>(new Uri(baseUrl, $"api/v1/w/{Uri.EscapeDataString(wallpaperId.Value)}"), apiKey, cancellationToken)).Map(detail => detail.Data.Tags);

    /// <summary>Downloads <paramref name="imageUrl"/> to <paramref name="path"/>: it is written to <c>{path}.part</c> and renamed when complete, so no truncated image is left behind.</summary>
    /// <returns><see cref="Unit"/>; or a <see cref="ScraperError"/> when the download or the write failed.</returns>
    public Task<Result<Unit, ScraperError>> DownloadAsync(Uri imageUrl, string path, CancellationToken cancellationToken)
        => RunAsync(async () =>
        {
            using var response = await http.GetAsync(imageUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            _ = response.EnsureSuccessStatusCode();
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var partPath = $"{path}.part";
            try
            {
                using var body = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                body.CancelAfter(ImageBodyTimeout);
                await using (var file = File.Create(partPath)) await response.Content.CopyToAsync(file, body.Token);
                File.Move(partPath, path, overwrite: true);
            }
            finally
            {
                if (File.Exists(partPath)) File.Delete(partPath);
            }

            return Unit.Instance;
        }, cancellationToken);

    private Task<Result<T, ScraperError>> GetJsonAsync<T>(Uri url, ApiKey apiKey, CancellationToken cancellationToken)
        => RunAsync(async () =>
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Options.Set(WallhavenApiKeyHandler.ApiKeyOption, apiKey);
            using var response = await http.SendAsync(request, cancellationToken);
            _ = response.EnsureSuccessStatusCode();
            // Wallhaven's web search answers 200 with HTML; say so instead of surfacing the JSON parser's "'<' is an invalid start of a value".
            if (response.Content.Headers.ContentType?.MediaType is { } mediaType && !mediaType.Contains("json", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Wallhaven sent {mediaType}, not JSON, for {url.AbsolutePath}; search paths must use the API (/api/v1/search).");

            return await response.Content.ReadFromJsonAsync<T>(cancellationToken) ?? throw new InvalidOperationException($"Wallhaven sent an empty response for {url.AbsolutePath}.");
        }, cancellationToken);

    private static async Task<Result<T, ScraperError>> RunAsync<T>(Func<Task<T>> request, CancellationToken cancellationToken)
    {
        try
        {
            return await Try.RunAsync(request, cancellationToken).ToResultAsync(exception => new ScraperError(exception.Message));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new Fail<T, ScraperError>(new ScraperError("The request timed out."));
        }
    }
}
