using AStarDev.WallhavenScraper.Configuration;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AStarDev.WallhavenScraper.Settings;

/// <summary>One search category row in the settings editor. Only whether it is searched is edited; its progress is kept as it was.</summary>
/// <param name="category">The stored category.</param>
/// <param name="progressText">The localised page and image progress.</param>
internal sealed partial class SearchCategoryViewModel(SearchCategory category, string progressText) : ObservableObject
{
    /// <summary>The category name.</summary>
    public string Name => category.Name;

    /// <summary>The Wallhaven tag id, as text.</summary>
    public string TagId => category.TagId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The page and image progress.</summary>
    public string ProgressText => progressText;

    /// <summary>Whether a Categories run searches it.</summary>
    [ObservableProperty]
    public partial bool IncludeInSearch { get; set; } = category.IncludeInSearch;

    /// <summary>The category with the edited include flag.</summary>
    public SearchCategory ToCategory() => category with { IncludeInSearch = IncludeInSearch };
}
