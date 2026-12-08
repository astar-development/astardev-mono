using AStarDev.CloudSync.Presentation;

namespace AStarDev.CloudSync.Presentation.Search;

/// <summary>One term the search can filter by, ticked or not.</summary>
internal sealed class SearchTermChoiceViewModel(Guid id, string label, bool selected) : ViewModelBase
{
    private bool isSelected = selected;

    /// <summary>The term's identity.</summary>
    public Guid Id => id;

    /// <summary>The term's text with its file count, for example <c>storm (42)</c>.</summary>
    public string Label => label;

    /// <summary>Whether the next search includes the term.</summary>
    public bool IsSelected
    {
        get => isSelected;
        set => SetProperty(ref isSelected, value);
    }
}
