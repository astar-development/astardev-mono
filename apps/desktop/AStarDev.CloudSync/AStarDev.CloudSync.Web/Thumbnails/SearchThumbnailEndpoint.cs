using Microsoft.AspNetCore.Http;

namespace AStarDev.CloudSync.Web.Thumbnails;

/// <summary>Streams local image thumbnails to the localhost-only Web UI.</summary>
internal static class SearchThumbnailEndpoint
{
    private const long MaxBytes = 50 * 1024 * 1024;
    private const FileAttributes OnlineOnly = FileAttributes.Offline | (FileAttributes)0x00040000 | (FileAttributes)0x00400000;

    private static readonly IReadOnlyDictionary<string, string> ContentTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".gif"] = "image/gif",
        [".webp"] = "image/webp",
        [".bmp"] = "image/bmp"
    };

    /// <summary>Serves a supported local image, leaving online-only files unread.</summary>
    /// <param name="path">The absolute local file path.</param>
    /// <param name="cancellationToken">Cancels request setup.</param>
    public static async Task<IResult> GetAsync(string? path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path)) return Results.NotFound();
        if (!ContentTypes.TryGetValue(Path.GetExtension(path), out var contentType)) return Results.NotFound();

        var file = new FileInfo(path);
        if (!file.Exists) return Results.NotFound();

        var attributes = file.Attributes;
        if (IsOnlineOnly(attributes) || file.Length is <= 0 or > MaxBytes) return Results.NotFound();

        var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length is <= 0 or > MaxBytes)
        {
            await stream.DisposeAsync();

            return Results.NotFound();
        }

        return Results.File(stream, contentType);
    }

    internal static bool IsOnlineOnly(FileAttributes attributes) => (attributes & OnlineOnly) != 0;
}
