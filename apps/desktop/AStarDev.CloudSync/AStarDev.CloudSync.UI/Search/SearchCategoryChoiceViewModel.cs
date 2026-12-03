using AStarDev.CloudSync.UI.Presentation;

namespace AStarDev.CloudSync.UI.Search;

/// <summary>One category the search can filter by, ticked or not.</summary>
internal sealed class SearchCategoryChoiceViewModel(Guid id, string name, bool selected) : ViewModelBase
{
    private bool isSelected = selected;

    /// <summary>The category's identity.</summary>
    public Guid Id => id;

    /// <summary>The category's name.</summary>
    public string Name => name;

    /// <summary>Whether the next search includes the category.</summary>
    public bool IsSelected
    {
        get => isSelected;
        set => SetProperty(ref isSelected, value);
    }
}
