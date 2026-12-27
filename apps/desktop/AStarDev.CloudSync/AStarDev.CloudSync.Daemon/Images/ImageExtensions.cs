using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.Daemon;

/// <summary>The extensions that mark a file as an image, in lower case and without the dot. <see cref="GetFileStatistics.ImagesOnly"/> and <see cref="ListImageFiles"/> both use this one list, so they agree on what an image is.</summary>
internal static class ImageExtensions
{
    /// <summary>Every image extension.</summary>
    public static IReadOnlyList<string> All { get; } =
        ["jpg", "jpeg", "jpe", "jfif", "png", "gif", "webp", "bmp", "tif", "tiff", "heic", "heif", "avif", "jxl", "svg", "ico", "raw", "dng", "cr2", "cr3", "nef", "nrw", "arw", "srf", "sr2", "orf", "rw2", "raf", "pef", "srw", "x3f"];

    /// <summary>Whether <paramref name="path"/> names an image by its extension.</summary>
    /// <param name="path">A file name or path.</param>
    public static bool IsImage(string path) => Path.GetExtension(path) is { Length: > 1 } extension && All.Contains(extension[1..].ToLowerInvariant());
}
