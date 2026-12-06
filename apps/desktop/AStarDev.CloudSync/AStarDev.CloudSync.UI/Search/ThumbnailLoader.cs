using AStarDev.FunctionalParadigm;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace AStarDev.CloudSync.UI.Search;

/// <summary>Decodes thumbnails from local files with Avalonia. It only ever reads the disk: a file the operating system marks as online-only is left alone, so nothing is downloaded.</summary>
internal sealed class ThumbnailLoader : IThumbnailLoader
{
    // Decoded at the largest tile size, so resizing a tile never reads the image again.
    private const int Width = 256;

    // shortcut: bigger images keep the placeholder so one page cannot exhaust memory; raise it if users have larger photos.
    private const long MaxBytes = 50 * 1024 * 1024;

    // FILE_ATTRIBUTE_OFFLINE, RECALL_ON_OPEN and RECALL_ON_DATA_ACCESS: reading such a Windows cloud file downloads it.
    private const FileAttributes OnlineOnly = FileAttributes.Offline | (FileAttributes)0x00040000 | (FileAttributes)0x00400000;

    /// <inheritdoc/>
    public async Task<IImage?> LoadAsync(string path, CancellationToken cancellationToken)
        => (await Try.RunAsync(token => Task.Run(() => Decode(path), token), cancellationToken))
            .ToResult(exception => exception)
            .Match(image => image, _ => null);

    private static IImage? Decode(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists || file.Length is 0 or > MaxBytes || (file.Attributes & OnlineOnly) != 0) return null;

        using var stream = file.OpenRead();

        return Bitmap.DecodeToWidth(stream, Width);
    }
}
