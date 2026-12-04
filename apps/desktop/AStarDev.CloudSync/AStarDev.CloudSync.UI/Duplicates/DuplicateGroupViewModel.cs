using System.Collections.ObjectModel;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.UI.Presentation;
using AStarDev.CloudSync.UI.Search;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.CloudSync.UI.Duplicates;

/// <summary>One group of byte-identical files, with the copies read so far. The copies come from the user's files, so <see cref="ToString"/> is redacted.</summary>
internal sealed class DuplicateGroupViewModel : ViewModelBase
{
    private int copyCount;

    /// <summary>Creates the group showing its first copies.</summary>
    /// <param name="group">The group as the daemon sent it.</param>
    /// <param name="heading">The group's heading, formatted.</param>
    /// <param name="copies">The rows of the copies the daemon sent with the group.</param>
    /// <param name="showMore">Reads the next copies into this group.</param>
    public DuplicateGroupViewModel(DuplicateGroupView group, string heading, IEnumerable<SearchResultRowViewModel> copies, Func<DuplicateGroupViewModel, Task> showMore)
    {
        Group = group;
        Heading = heading;
        Copies = [.. copies];
        copyCount = group.CopyCount;
        ShowMoreCopiesCommand = new AsyncRelayCommand(() => showMore(this));
    }

    /// <summary>The group as the daemon sent it; its key asks for more copies.</summary>
    public DuplicateGroupView Group { get; }

    /// <summary>How many copies, their size and the space they waste.</summary>
    public string Heading { get; }

    /// <summary>The name of the account that holds the copies.</summary>
    public string AccountName => Group.AccountName;

    /// <summary>The copies read so far, in path order.</summary>
    public ObservableCollection<SearchResultRowViewModel> Copies { get; }

    /// <summary>True while the group holds copies not yet read.</summary>
    public bool CanShowMoreCopies => Copies.Count < copyCount;

    /// <summary>Reads the next copies.</summary>
    public IAsyncRelayCommand ShowMoreCopiesCommand { get; }

    /// <summary>Adds copies read after the first and refreshes <see cref="CanShowMoreCopies"/>.</summary>
    /// <param name="rows">The new rows, in path order.</param>
    /// <param name="total">How many copies the group holds now; it shrinks when copies were removed since the group was listed.</param>
    public void Add(IReadOnlyList<SearchResultRowViewModel> rows, int total)
    {
        foreach (var row in rows) Copies.Add(row);

        copyCount = rows.Count == 0 ? Copies.Count : total;

        OnPropertyChanged(nameof(CanShowMoreCopies));
    }

    /// <summary>Returns a redacted form, because the copies come from the user's files.</summary>
    public override string ToString() => "DuplicateGroupViewModel(redacted)";
}
