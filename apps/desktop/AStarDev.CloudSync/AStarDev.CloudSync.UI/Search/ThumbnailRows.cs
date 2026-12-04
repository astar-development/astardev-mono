namespace AStarDev.CloudSync.UI.Search;

/// <summary>Draws thumbnails for rows of files, shared by the screens that list files.</summary>
internal static class ThumbnailRows
{
    private static readonly HashSet<string> imageExtensions = new([".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp"], StringComparer.OrdinalIgnoreCase);

    /// <summary>The file to draw a thumbnail from: <paramref name="localPath"/> when <paramref name="name"/> is an image, otherwise <see langword="null"/>.</summary>
    /// <param name="name">The file name.</param>
    /// <param name="localPath">The absolute local path; <see langword="null"/> when the file is not on disk.</param>
    public static string? ImagePath(string name, string? localPath) => imageExtensions.Contains(Path.GetExtension(name)) ? localPath : null;

    /// <summary>Reads the thumbnails of the rows that have an image, one at a time so a page of large photos never decodes them all at once.</summary>
    /// <param name="loader">Reads the images.</param>
    /// <param name="rows">The rows to fill.</param>
    /// <param name="cancellationToken">Checked rather than passed on as a failure, because leaving the page is not one; a thumbnail read after it is cancelled is disposed.</param>
    public static async Task LoadAsync(IThumbnailLoader loader, IReadOnlyList<SearchResultRowViewModel> rows, CancellationToken cancellationToken)
    {
        foreach (var row in rows)
        {
            if (cancellationToken.IsCancellationRequested) return;
            if (row.ImagePath is not { } path) continue;

            var image = await loader.LoadAsync(path, CancellationToken.None);
            if (cancellationToken.IsCancellationRequested)
            {
                (image as IDisposable)?.Dispose();

                return;
            }

            row.Thumbnail = image;
        }
    }
}
