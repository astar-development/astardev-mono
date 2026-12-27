using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Videos;

namespace AStarDev.PhotoAndFileManager.Photos;

/// <summary>
/// Thumbnails on disk, one WebP file per photo version named after the item id and its local hash, so a changed photo gets a new thumbnail.
/// Each is made on first request, at most <see cref="Concurrency"/> at a time and off the calling thread.
/// A file's modified time records when it was last used; when the folder grows past its cap the least recently used files are deleted.
/// </summary>
/// <param name="folder">The cache folder; created on first write.</param>
/// <param name="capacityBytes">The most the folder may hold.</param>
/// <param name="time">Stamps each use, for least-recently-used eviction.</param>
/// <param name="frames">Grabs a frame of a video for its thumbnail; without it a video gets none, so a placeholder is shown.</param>
internal sealed class ThumbnailCache(string folder, long capacityBytes, TimeProvider time, VideoFrames? frames = null)
{
    /// <summary>The configuration key for the cap in bytes.</summary>
    public const string CapacityKey = "PhotoIndex:ThumbnailCacheBytes";

    /// <summary>The default cap: 2 GiB.</summary>
    public const long DefaultCapacity = 2L * 1024 * 1024 * 1024;

    /// <summary>The longer side of a thumbnail in pixels.</summary>
    public const int EdgePixels = 256;

    /// <summary>How many thumbnails are made at once.</summary>
    public const int Concurrency = 2;

    private const string Extension = ".webp";

    private readonly SemaphoreSlim makers = new(Concurrency);
    private readonly Lock gate = new();
    private long? used;

    /// <summary>Builds <c>&lt;cache home&gt;/astardev-photomanager/thumbs</c>; nothing is created on disk.</summary>
    /// <param name="xdgCacheHome">The <c>XDG_CACHE_HOME</c> value. Null, empty or white space means unset.</param>
    /// <param name="homeDirectory">The user's home folder, used with <c>.cache</c> when <paramref name="xdgCacheHome"/> is unset.</param>
    public static string DefaultFolder(string? xdgCacheHome, string homeDirectory)
        => Path.Combine(string.IsNullOrWhiteSpace(xdgCacheHome) ? Path.Combine(homeDirectory, ".cache") : xdgCacheHome, "astardev-photomanager", "thumbs");

    /// <summary>The thumbnail of a photo, made now if the cache has none for this version of it.</summary>
    /// <param name="itemId">CloudSync's item id.</param>
    /// <param name="version">The photo's local hash, or anything else that changes when its content does.</param>
    /// <param name="localPath">The photo on disk.</param>
    /// <param name="orientation">The stored EXIF orientation.</param>
    /// <param name="cancellationToken">Cancels a request whose photo scrolled out of view; cancellation propagates as <see cref="OperationCanceledException"/>.</param>
    /// <returns>The thumbnail file; none when the photo cannot be decoded or the thumbnail cannot be written, so a placeholder is shown.</returns>
    public async Task<Option<string>> GetAsync(Guid itemId, string version, string localPath, int? orientation, CancellationToken cancellationToken)
    {
        var path = Path.Combine(folder, $"{itemId:N}-{version.Replace('/', '_').Replace('+', '-').TrimEnd('=')}{Extension}");
        if (Touch(path)) return path;

        await makers.WaitAsync(cancellationToken);
        try
        {
            if (!VideoExtensions.IsVideo(localPath)) return await Task.Run(() => Make(path, localPath, orientation, cancellationToken), cancellationToken);
            if (frames is null) return Option.None<string>();

            var frame = Path.Combine(Path.GetTempPath(), $"astardev-photomanager-frame-{Guid.NewGuid():N}.jpg");
            try
            {
                return await frames.GrabAsync(localPath, frame, EdgePixels * 2, cancellationToken) is Ok<Unit, string>
                    ? await Task.Run(() => Make(path, frame, null, cancellationToken), cancellationToken)
                    : Option.None<string>();
            }
            finally
            {
                File.Delete(frame);
            }
        }
        finally
        {
            _ = makers.Release();
        }
    }

    private bool Touch(string path)
        => Try.Run(() =>
        {
            if (!File.Exists(path)) return false;

            File.SetLastWriteTimeUtc(path, time.GetUtcNow().UtcDateTime);

            return true;
        }).Match(found => found, _ => false);

    private Option<string> Make(string path, string localPath, int? orientation, CancellationToken cancellationToken)
    {
        if (Touch(path)) return path;

        return PhotoRenderer.Render(localPath, orientation, EdgePixels).Bind(bytes =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            return Try.Run(() =>
            {
                _ = Directory.CreateDirectory(folder);
                var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
                File.WriteAllBytes(temporary, bytes);
                File.SetLastWriteTimeUtc(temporary, time.GetUtcNow().UtcDateTime);
                File.Move(temporary, path, true);
                Evict(path, bytes.Length);

                return Option.Some(path);
            }).Match(written => written, _ => Option.None<string>());
        });
    }

    private void Evict(string added, long size)
    {
        lock (gate)
        {
            used = (used ?? Files().Where(file => file.FullName != added).Sum(file => file.Length)) + size;
            if (used <= capacityBytes) return;

            foreach (var file in Files().Where(file => file.FullName != added).OrderBy(file => file.LastWriteTimeUtc))
            {
                var length = file.Length;
                _ = Try.Run(() =>
                {
                    file.Delete();
                    used -= length;

                    return Unit.Instance;
                });
                if (used <= capacityBytes) return;
            }
        }
    }

    private IEnumerable<FileInfo> Files() => new DirectoryInfo(folder).EnumerateFiles($"*{Extension}");
}
