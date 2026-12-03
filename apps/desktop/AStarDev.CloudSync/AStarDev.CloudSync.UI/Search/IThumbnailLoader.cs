using Avalonia.Media;

namespace AStarDev.CloudSync.UI.Search;

/// <summary>Reads small images of local files.</summary>
internal interface IThumbnailLoader
{
    /// <summary>Reads a downscaled image of the file, off the calling thread.</summary>
    /// <param name="path">The absolute path of a local image file.</param>
    /// <param name="cancellationToken">Cancelling surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>The image, which the caller disposes; <see langword="null"/> when the file cannot be drawn or reading it would download it.</returns>
    Task<IImage?> LoadAsync(string path, CancellationToken cancellationToken);
}
