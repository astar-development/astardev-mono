using AStarDev.CloudSync.UI.Search;

namespace AStarDev.CloudSync.UI.Duplicates;

/// <summary>One copy of a duplicate group, shown as a search row, that the user can choose for removal. The path comes from the user's files, so <see cref="ToString"/> is redacted.</summary>
internal sealed class DuplicateCopyRowViewModel : SearchResultRowViewModel
{
    private bool isSelected;
    private bool canSelect = true;

    /// <summary>The copy's identity, which a removal names.</summary>
    public required Guid ItemId { get; init; }

    /// <summary>The group that decides whether another copy may be chosen; set when the row joins it.</summary>
    internal DuplicateGroupViewModel? Group { get; set; }

    /// <summary>True when the copy is chosen for removal. Choosing it is ignored when it would leave the group with no copy.</summary>
    public bool IsSelected
    {
        get => isSelected;
        set
        {
            if (value && !isSelected && Group is { MaySelectAnother: false })
            {
                // Tell the check box the change was refused, so it unticks.
                OnPropertyChanged();

                return;
            }

            if (SetProperty(ref isSelected, value)) Group?.RefreshSelection();
        }
    }

    /// <summary>False for the copies left once every other copy is chosen, so one always stays.</summary>
    public bool CanSelect
    {
        get => canSelect;
        internal set => SetProperty(ref canSelect, value);
    }

    /// <summary>Returns a redacted form, because the path comes from the user's files.</summary>
    public override string ToString() => "DuplicateCopyRowViewModel(redacted)";
}
