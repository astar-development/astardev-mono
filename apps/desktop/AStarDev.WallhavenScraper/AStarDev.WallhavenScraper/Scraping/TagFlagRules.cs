using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Database;

namespace AStarDev.WallhavenScraper.Scraping;

/// <summary>Turns a wallpaper's Wallhaven tags into the flags that decide whether and where it is saved.</summary>
internal static class TagFlagRules
{
    /// <summary>
    /// One flag per distinct tag. A stored tag keeps its flags and takes the current name and category. A new tag is not ignored and not a name,
    /// and is famous when its category is one of <paramref name="personCategories"/> (any case) and its name starts upper-case, which rules out
    /// descriptive tags such as "finger pointing".
    /// </summary>
    public static IReadOnlyList<TagFlag> Resolve(IReadOnlyList<WallhavenTag> tags, IReadOnlyDictionary<WallhavenTagId, TagFlag> stored, IReadOnlyList<string> personCategories)
        => [.. tags.DistinctBy(tag => tag.Id).Select(tag => stored.TryGetValue(new WallhavenTagId(tag.Id), out var flag)
            ? flag with { Name = tag.Name, Category = tag.Category }
            : new TagFlag(new WallhavenTagId(tag.Id), tag.Name, tag.Category, false, false, IsFamous(tag, personCategories)))];

    private static bool IsFamous(WallhavenTag tag, IReadOnlyList<string> personCategories)
        => tag.Name.Length > 0 && char.IsUpper(tag.Name[0]) && personCategories.Contains(tag.Category, StringComparer.OrdinalIgnoreCase);
}
