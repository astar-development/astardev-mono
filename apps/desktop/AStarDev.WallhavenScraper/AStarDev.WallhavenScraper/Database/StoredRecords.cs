using AStarDev.WallhavenScraper.Configuration;

namespace AStarDev.WallhavenScraper.Database;

/// <summary>A Wallhaven tag category whose upper-case tags name a person.</summary>
/// <param name="Name">The Wallhaven tag category name, for example <c>Models</c>.</param>
public sealed record PersonCategory(string Name);

/// <summary>A person whose wallpapers go under the famous folder.</summary>
/// <param name="Name">The person's name as Wallhaven tags it, for example <c>Margot Robbie</c>.</param>
public sealed record FamousPerson(string Name);

/// <summary>What the owner decided about one Wallhaven tag.</summary>
/// <param name="TagId">The Wallhaven tag.</param>
/// <param name="Name">The tag name.</param>
/// <param name="Category">The Wallhaven tag category.</param>
/// <param name="Ignore">A wallpaper with this tag is not downloaded.</param>
/// <param name="IsName">The tag names a person, so it becomes a folder segment.</param>
/// <param name="Famous">The wallpaper goes under the famous folder.</param>
public sealed record TagFlag(WallhavenTagId TagId, string Name, string Category, bool Ignore, bool IsName, bool Famous);

/// <summary>A wallpaper downloaded before, so it is never fetched again.</summary>
/// <param name="WallpaperId">The Wallhaven wallpaper.</param>
public sealed record DownloadedWallpaper(WallpaperId WallpaperId);

/// <summary>A wallpaper skipped for an ignored tag, so it is never fetched again.</summary>
/// <param name="WallpaperId">The Wallhaven wallpaper.</param>
public sealed record IgnoredWallpaper(WallpaperId WallpaperId);

/// <summary>A tag waiting to be sent to the photo and file manager for a downloaded file.</summary>
/// <param name="LocalPath">The downloaded file.</param>
/// <param name="TagText">The tag name.</param>
/// <param name="CategoryName">The Wallhaven tag category, used as the category name in the photo and file manager.</param>
public sealed record PendingTag(string LocalPath, string TagText, string CategoryName);
