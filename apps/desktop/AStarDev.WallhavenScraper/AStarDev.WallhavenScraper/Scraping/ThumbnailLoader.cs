using AStarDev.FunctionalParadigm;
using AStarDev.WallhavenScraper.Application;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace AStarDev.WallhavenScraper.Scraping;

/// <summary>Reads small images of wallpapers already saved to disk.</summary>
internal interface IThumbnailLoader
{
    /// <summary>Reads a downscaled image of the file, off the calling thread.</summary>
    /// <param name="path">The absolute path of a saved wallpaper.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The image, which the caller disposes; <see langword="null"/> when the file cannot be decoded.</returns>
    Task<IImage?> LoadAsync(string path, CancellationToken cancellationToken);
}

/// <summary>Decodes thumbnails from saved wallpapers with Avalonia, at <see cref="Width"/> pixels wide; nothing is fetched from Wallhaven.</summary>
internal sealed class ThumbnailLoader : IThumbnailLoader
{
    /// <summary>The thumbnail's width in pixels, the widest gallery tile, so no tile is upscaled; the height keeps the aspect ratio.</summary>
    public const int Width = UiPreferences.MaxTileWidth;

    /// <inheritdoc/>
    public async Task<IImage?> LoadAsync(string path, CancellationToken cancellationToken)
        => (await Try.RunAsync(token => Task.Run(() => Decode(path), token), cancellationToken))
            .ToResult(exception => exception)
            .Match(image => image, _ => null);

    private static IImage? Decode(string path)
    {
        using var stream = File.OpenRead(path);

        return Bitmap.DecodeToWidth(stream, Width);
    }
}
