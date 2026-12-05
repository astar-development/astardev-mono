using AStarDev.FunctionalParadigm;
using AStarDev.Utilities;
using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Database;

namespace AStarDev.WallhavenScraper.Scraping;

/// <summary>The old scraper's folder and file naming rules.</summary>
internal static class SaveLocation
{
    private const int MaxSegmentLength = 100;

    /// <summary>
    /// The file a wallpaper is saved as: <see cref="ScraperSettings.BaseDirectoryFamous"/> when any tag is famous, else <see cref="ScraperSettings.BaseDirectory"/>;
    /// then the name and famous tags slugged and joined by <c>_</c>, when there are any; then the category slug; then
    /// <c>{famous tags}_{wallhavenId}{extension}</c>, or <c>{wallhavenId}{extension}</c> without famous tags.
    /// </summary>
    /// <example><c>Jane Doe</c> famous in <c>Hot Wallpapers</c>: <c>{famous root}/jane-doe/hot-wallpapers/Jane_Doe_{id}.jpg</c>.</example>
    /// <returns>
    /// The full file path; or a <see cref="ScraperError"/> when the root is not set, the id is not letters and digits only (Wallhaven's form), or the path
    /// would leave the root. Ids, tags and category names come from outside, so this keeps every file under its root.
    /// </returns>
    public static Result<string, ScraperError> For(ScraperSettings settings, string categoryName, WallpaperId wallpaperId, string extension, IReadOnlyList<TagFlag> tags)
    {
        var root = tags.Any(tag => tag.Famous) ? settings.BaseDirectoryFamous : settings.BaseDirectory;
        if (string.IsNullOrWhiteSpace(root)) return Refuse("The save folder is not set.");
        if (wallpaperId.Value.Length == 0 || !wallpaperId.Value.All(char.IsAsciiLetterOrDigit)) return Refuse($"The wallpaper id {wallpaperId.Value} is not letters and digits.");

        var names = Join(tags.Where(tag => tag.IsName || tag.Famous).Select(tag => tag.Name.ToDirectorySlug().RemoveInvalidFileNameCharacters().Trim('.')));
        var prefix = Join(tags.Where(tag => tag.Famous).Select(tag => tag.Name.Trim().Replace(' ', '_').RemoveInvalidFileNameCharacters()));
        var fileName = prefix.Length == 0 ? $"{wallpaperId.Value}{extension}" : $"{prefix}_{wallpaperId.Value}{extension}";
        var path = Path.Combine(root, names, categoryName.ToDirectorySlug().RemoveInvalidFileNameCharacters(), fileName);
        var fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;

        return Path.GetFullPath(path).StartsWith(fullRoot, StringComparison.Ordinal) ? new Ok<string, ScraperError>(path) : Refuse($"The file for {wallpaperId.Value} would be saved outside {root}.");
    }

    /// <summary>
    /// The file extension for a wallpaper, with its dot: from the MIME type Wallhaven reports (JPEG, PNG, GIF, WebP), else from the image URL,
    /// else <c>.jpg</c>. The old scraper's <c>ToFileExtension()</c> had no source, so this mapping is new.
    /// </summary>
    public static string Extension(SearchWallpaper wallpaper) => wallpaper.FileType switch
    {
        "image/jpeg" or "image/jpg" => ".jpg",
        "image/png" => ".png",
        "image/gif" => ".gif",
        "image/webp" => ".webp",
        _ => Uri.TryCreate(wallpaper.Path, UriKind.Absolute, out var url) && Path.GetExtension(url.AbsolutePath) is { Length: > 1 } fromUrl ? fromUrl : ".jpg"
    };

    private static Fail<string, ScraperError> Refuse(string reason) => new(new ScraperError(reason));

    private static string Join(IEnumerable<string> parts) => string.Join('_', parts.Where(part => part.Length > 0)).TruncateIfRequired(MaxSegmentLength);
}
