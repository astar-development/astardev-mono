using AStarDev.WallhavenScraper.Configuration;

namespace AStarDev.WallhavenScraper.Scraping;

/// <summary>
/// Sends the Wallhaven API key, taken from the request's <see cref="ApiKeyOption"/>, as <c>X-API-Key</c> on <c>/api/</c> requests only.
/// Every other request (image downloads from the CDN) loses the header, so the key never leaves the API.
/// </summary>
internal sealed class WallhavenApiKeyHandler : DelegatingHandler
{
    /// <summary>The header that carries the key.</summary>
    public const string HeaderName = "X-API-Key";

    /// <summary>The request option holding the key to send.</summary>
    public static readonly HttpRequestOptionsKey<ApiKey> ApiKeyOption = new("Wallhaven.ApiKey");

    /// <summary>Whether <paramref name="request"/> goes to the Wallhaven API.</summary>
    public static bool IsApiRequest(HttpRequestMessage request) => request.RequestUri?.AbsolutePath.StartsWith("/api/", StringComparison.Ordinal) == true;

    /// <inheritdoc/>
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        _ = request.Headers.Remove(HeaderName);
        if (IsApiRequest(request) && request.Options.TryGetValue(ApiKeyOption, out var key) && key.IsSet) request.Headers.Add(HeaderName, key.Value);

        return base.SendAsync(request, cancellationToken);
    }
}
