using System.Collections.ObjectModel;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Presentation.Search;

/// <summary>
/// Duplicate mode: groups of byte-identical files per account, most wasted space first, whose copies match every search filter. The daemon finds, filters and pages the groups, and pages the copies of a large group; the screen holds one page of groups.
/// The sorts do not apply, because groups stay most wasted space first.
/// </summary>
internal sealed partial class SearchViewModel
{
    private const int GroupPageSize = 20;
    private const int CopyPageSize = 5;
    private const int MoreCopiesSize = 100;

    private GetDuplicateGroups appliedGroups = new(0, GroupPageSize, CopyPageSize);
    private bool duplicatesOnly;
    private int groupTotal;
    private long wastedBytes;
    private int unhashedFiles;

    /// <summary>True to show groups of identical files instead of single files. Changing it runs the search again with the filters as typed.</summary>
    public bool DuplicatesOnly
    {
        get => duplicatesOnly;
        set
        {
            if (!SetProperty(ref duplicatesOnly, value)) return;

            SortByNameCommand.NotifyCanExecuteChanged();
            SortBySizeCommand.NotifyCanExecuteChanged();
            SortByCategoryCommand.NotifyCanExecuteChanged();
            OnPropertyChanged(nameof(EmptyText));
            SearchCommand.Execute(null);
        }
    }

    /// <summary>Label of the duplicate mode toggle.</summary>
    public string DuplicatesOnlyLabel => localisation.Get(SearchText.DuplicatesOnly);

    /// <summary>The groups of the shown page in duplicate mode.</summary>
    public ObservableCollection<DuplicateGroupViewModel> Groups { get; } = [];

    /// <summary>How many files were not checked because they have no hash yet, so an empty list is not taken as complete; <see langword="null"/> when every file was checked or outside duplicate mode.</summary>
    public string? UnhashedText => !duplicatesOnly || unhashedFiles == 0 ? null : localisation.FormatCount(DuplicatesText.Unhashed, unhashedFiles, ("count", culture.FormatNumber(unhashedFiles)));

    /// <summary>Label of the button that reads more copies of a group.</summary>
    public string MoreCopiesLabel => localisation.Get(DuplicatesText.MoreCopies);

    private string GroupSummary => localisation.FormatCount(
        DuplicatesText.Summary,
        groupTotal,
        ("from", culture.FormatNumber(Groups.Count == 0 ? 0 : appliedGroups.Skip + 1)),
        ("to", culture.FormatNumber(appliedGroups.Skip + Groups.Count)),
        ("total", culture.FormatNumber(groupTotal)),
        ("wasted", culture.FormatBytes(wastedBytes)));

    // The daemon's minimum size is inclusive, so one byte more keeps larger-than strict, as for files; the largest size cannot grow.
    private Task SearchGroupsAsync(long? larger, long? smaller, CancellationToken cancellationToken)
        => LoadGroupsAsync(
            appliedGroups with
            {
                Name = NameFilter.Trim(),
                Term = TermFilter.Trim(),
                MinimumSize = larger < long.MaxValue ? larger + 1 : larger,
                SmallerThan = smaller,
                TermIds = SearchCategoryFilterViewModel.SelectedTermIds(Categories),
                IncludeFolders = IncludeFolders,
                TermInsideWords = TermInsideWords,
                Skip = 0
            },
            cancellationToken);

    private Task PageGroupsAsync(int by) => LoadGroupsAsync(appliedGroups with { Skip = Math.Max(0, appliedGroups.Skip + by) }, CancellationToken.None);

    // A reply that a newer request has replaced is dropped; a failure keeps the page shown.
    private async Task LoadGroupsAsync(GetDuplicateGroups query, CancellationToken cancellationToken)
    {
        var asked = ++version;
        var reply = await QueryAsync(query, cancellationToken);
        if (asked != version) return;

        switch (reply)
        {
            case Ok<DuplicateGroupsView, ConnectFailure> ok:
                appliedGroups = query;
                Show(ok.Value);
                break;
            case Fail<DuplicateGroupsView, ConnectFailure> fail:
                ErrorMessage = fail.Error.Message;
                break;
        }
    }

    private void Show(DuplicateGroupsView view)
    {
        Results.Clear();
        Groups.Clear();
        foreach (var group in view.Groups) Groups.Add(new DuplicateGroupViewModel(group, Heading(group), group.Copies.Select(copy => Row(group, copy)), ShowMoreCopiesAsync));

        groupTotal = view.Total;
        wastedBytes = view.WastedBytes;
        unhashedFiles = view.UnhashedFiles;
        ShowPage();
    }

    private async Task ShowMoreCopiesAsync(DuplicateGroupViewModel group)
    {
        var key = group.Group;
        switch (await QueryAsync(new GetDuplicateCopies(key.AccountId, key.Size, key.Hash, group.Copies.Count, MoreCopiesSize), CancellationToken.None))
        {
            case Ok<DuplicateCopiesView, ConnectFailure> ok:
                DuplicateCopyRowViewModel[] rows = [.. ok.Value.Copies.Select(copy => Row(key, copy))];
                group.Add(rows, ok.Value.Total);
                break;
            case Fail<DuplicateCopiesView, ConnectFailure> fail:
                ErrorMessage = fail.Error.Message;
                break;
        }
    }

    private string Heading(DuplicateGroupView group)
        => localisation.Format(DuplicatesText.Group, ("count", culture.FormatNumber(group.CopyCount)), ("size", culture.FormatBytes(group.Size)), ("wasted", culture.FormatBytes(group.WastedBytes)));

    private DuplicateCopyRowViewModel Row(DuplicateGroupView group, DuplicateCopyView copy)
    {
        var name = copy.Path[(copy.Path.LastIndexOf('/') + 1)..];

        return new DuplicateCopyRowViewModel
        {
            ItemId = copy.ItemId,
            Name = name,
            Path = copy.Path,
            SizeText = culture.FormatBytes(group.Size),
            CategoriesText = string.Join(", ", copy.Categories),
            AccountName = group.AccountName,
            TileText = copy.Term ?? localisation.Get(SearchText.Tile_Generic),
            ImagePath = ThumbnailRows.ImagePath(name, copy.LocalPath)
        };
    }
}
