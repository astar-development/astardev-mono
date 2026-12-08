namespace AStarDev.CloudSync.Presentation.Search;

/// <summary>Finds local image paths that can be used by each UI to render thumbnails.</summary>
internal static class ThumbnailRows
{
    private static readonly HashSet<string> imageExtensions = new([".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp"], StringComparer.OrdinalIgnoreCase);

    /// <summary>The file to draw a thumbnail from: <paramref name="localPath"/> when <paramref name="name"/> has a supported image extension, otherwise <see langword="null"/>.</summary>
    /// <param name="name">The file name.</param>
    /// <param name="localPath">The absolute local path; <see langword="null"/> when the file is not on disk.</param>
    public static string? ImagePath(string name, string? localPath) => imageExtensions.Contains(Path.GetExtension(name)) ? localPath : null;
}
