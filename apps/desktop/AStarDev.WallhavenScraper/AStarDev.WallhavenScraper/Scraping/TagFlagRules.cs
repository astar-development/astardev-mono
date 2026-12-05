using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Database;

namespace AStarDev.WallhavenScraper.Scraping;

/// <summary>Turns a wallpaper's Wallhaven tags into the flags that decide whether and where it is saved.</summary>
internal static class TagFlagRules
{
    /// <summary>
    /// One flag per distinct tag. A stored tag keeps its flags and takes the current name and category. A new tag is not ignored. It is a name when its
    /// category is one of <paramref name="personCategories"/> (any case) and its name starts upper-case, which rules out descriptive tags such as
    /// "finger pointing". A name is famous only when it is in <paramref name="famousPeople"/> (any case): Wallhaven's categories cannot tell a
    /// well-known person from an unknown one.
    /// </summary>
    public static IReadOnlyList<TagFlag> Resolve(IReadOnlyList<WallhavenTag> tags, IReadOnlyDictionary<WallhavenTagId, TagFlag> stored, IReadOnlyList<string> personCategories, IReadOnlyList<string> famousPeople)
    {
        var famous = new HashSet<string>(famousPeople, StringComparer.OrdinalIgnoreCase);

        return [.. tags.DistinctBy(tag => tag.Id).Select(tag => stored.TryGetValue(new WallhavenTagId(tag.Id), out var flag)
            ? flag with { Name = tag.Name, Category = tag.Category }
            : New(tag))];

        TagFlag New(WallhavenTag tag)
        {
            var isName = tag.Name.Length > 0 && char.IsUpper(tag.Name[0]) && personCategories.Contains(tag.Category, StringComparer.OrdinalIgnoreCase);

            return new TagFlag(new WallhavenTagId(tag.Id), tag.Name, tag.Category, false, isName, isName && famous.Contains(tag.Name.Trim()));
        }
    }
}
