using System.Text.Json.Serialization;

namespace AStarDev.WallhavenScraper.Scraping;

/// <summary>One page of a Wallhaven API search (<c>/api/v1/search</c>).</summary>
/// <param name="Data">The wallpapers on the page.</param>
/// <param name="Meta">The paging details of the whole search.</param>
internal sealed record SearchPage([property: JsonPropertyName("data")] IReadOnlyList<SearchWallpaper> Data, [property: JsonPropertyName("meta")] SearchMeta Meta);

/// <summary>A wallpaper in a search page.</summary>
/// <param name="Id">The Wallhaven wallpaper id.</param>
/// <param name="FileType">The image MIME type, for example <c>image/jpeg</c>.</param>
/// <param name="Path">The full image URL.</param>
internal sealed record SearchWallpaper([property: JsonPropertyName("id")] string Id, [property: JsonPropertyName("file_type")] string FileType, [property: JsonPropertyName("path")] string Path);

/// <summary>The paging details of a search.</summary>
/// <param name="LastPage">The search's page count.</param>
/// <param name="Total">The search's wallpaper count.</param>
internal sealed record SearchMeta([property: JsonPropertyName("last_page")] int LastPage, [property: JsonPropertyName("total")] int Total);

/// <summary>The Wallhaven API wallpaper detail (<c>/api/v1/w/{id}</c>); only the tags are read.</summary>
/// <param name="Data">The wallpaper detail.</param>
internal sealed record WallpaperDetail([property: JsonPropertyName("data")] WallpaperDetailData Data);

/// <summary>The part of a wallpaper detail the scraper reads.</summary>
/// <param name="Tags">The wallpaper's tags.</param>
internal sealed record WallpaperDetailData([property: JsonPropertyName("tags")] IReadOnlyList<WallhavenTag> Tags);

/// <summary>A Wallhaven tag on a wallpaper.</summary>
/// <param name="Id">The Wallhaven tag id.</param>
/// <param name="Name">The tag name.</param>
/// <param name="Category">The Wallhaven tag category, for example <c>Models</c>.</param>
internal sealed record WallhavenTag([property: JsonPropertyName("id")] long Id, [property: JsonPropertyName("name")] string Name, [property: JsonPropertyName("category")] string Category);
