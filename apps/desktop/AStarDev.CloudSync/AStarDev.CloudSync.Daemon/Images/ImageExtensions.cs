using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.Daemon;

/// <summary>The extensions that mark a file as an image, in lower case and without the dot. <see cref="GetFileStatistics.ImagesOnly"/> and <see cref="ListImageFiles"/> both use this one list, so they agree on what an image is.</summary>
internal static class ImageExtensions
{
    /// <summary>Every image extension.</summary>
    public static IReadOnlyList<string> All { get; } =
        ["jpg", "jpeg", "jpe", "jfif", "png", "gif", "webp", "bmp", "tif", "tiff", "heic", "heif", "avif", "jxl", "svg", "ico", "raw", "dng", "cr2", "cr3", "nef", "nrw", "arw", "srf", "sr2", "orf", "rw2", "raf", "pef", "srw", "x3f"];
}
