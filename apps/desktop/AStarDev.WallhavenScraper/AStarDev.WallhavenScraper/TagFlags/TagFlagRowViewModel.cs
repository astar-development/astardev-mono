using AStarDev.WallhavenScraper.Database;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AStarDev.WallhavenScraper.TagFlags;

/// <summary>One tag in the tag flag editor. Its three flags are edited; its name and category are Wallhaven's.</summary>
/// <param name="flag">The stored flag.</param>
internal sealed partial class TagFlagRowViewModel(TagFlag flag) : ObservableObject
{
    private TagFlag saved = flag;

    /// <summary>The tag name.</summary>
    public string Name => saved.Name;

    /// <summary>The Wallhaven tag category.</summary>
    public string Category => saved.Category;

    /// <summary>A wallpaper with this tag is not downloaded.</summary>
    [ObservableProperty]
    public partial bool Ignore { get; set; } = flag.Ignore;

    /// <summary>The tag names a person, so it becomes a folder segment.</summary>
    [ObservableProperty]
    public partial bool IsName { get; set; } = flag.IsName;

    /// <summary>The wallpaper goes under the famous folder.</summary>
    [ObservableProperty]
    public partial bool Famous { get; set; } = flag.Famous;

    /// <summary>Whether a flag differs from the stored one.</summary>
    public bool IsChanged => ToFlag() != saved;

    /// <summary>The flag with the edited values.</summary>
    public TagFlag ToFlag() => saved with { Ignore = Ignore, IsName = IsName, Famous = Famous };

    /// <summary>Takes the edited values as stored, after a save.</summary>
    public void MarkSaved() => saved = ToFlag();
}
