using System.Collections.ObjectModel;
using System.Globalization;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.UI.Connection;
using AStarDev.CloudSync.UI.Localisation;
using AStarDev.CloudSync.UI.Navigation;
using AStarDev.CloudSync.UI.Presentation;
using AStarDev.CloudSync.UI.Search;
using AStarDev.CloudSync.UI.Settings;
using AStarDev.FunctionalParadigm;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.CloudSync.UI.Duplicates;

/// <summary>
/// The Duplicates screen: groups of byte-identical files per account, most wasted space first, filtered by name, minimum size and category. The daemon finds, filters and pages the groups, and pages the copies of a large group; the screen holds one page of groups.
/// A local image shows a small picture read off the UI thread, as on the Search screen; every other file shows its first term.
/// </summary>
internal sealed partial class DuplicatesViewModel : ViewModelBase, IScreen
{
    private const int PageSize = 20;
    private const int CopyPageSize = 5;
    private const int MoreCopiesSize = 100;

    private readonly ILocalisationService localisation;
    private readonly ICultureService culture;
    private readonly Func<IIpcClient> createClient;
    private readonly IThumbnailLoader loader;
    private GetDuplicateGroups applied = new(0, PageSize, CopyPageSize);
    private CancellationTokenSource thumbnails = new();
    private int version;
    private int total;
    private long wastedBytes;
    private int unhashedFiles;
    private string? errorMessage;

    /// <summary>Creates the screen with no groups until it is opened.</summary>
    /// <param name="localisation">Supplies every text.</param>
    /// <param name="culture">Formats the numbers and sizes.</param>
    /// <param name="createClient">Creates a fresh client per request; one client is one connection.</param>
    /// <param name="loader">Reads the thumbnails.</param>
    /// <param name="time">Times the save of a new thumbnail size.</param>
    public DuplicatesViewModel(ILocalisationService localisation, ICultureService culture, Func<IIpcClient> createClient, IThumbnailLoader loader, TimeProvider time)
    {
        this.localisation = localisation;
        this.culture = culture;
        this.createClient = createClient;
        this.loader = loader;
        ThumbnailSize = new ThumbnailSizeViewModel(SettingKeys.DuplicatesThumbnailSize, createClient, time, localisation, message => ErrorMessage = message);
        OpenCommand = new AsyncRelayCommand(() => OpenAsync(CancellationToken.None), AsyncRelayCommandOptions.AllowConcurrentExecutions);
        NextPageCommand = new AsyncRelayCommand(() => LoadAsync(applied with { Skip = applied.Skip + PageSize }, CancellationToken.None));
        PreviousPageCommand = new AsyncRelayCommand(() => LoadAsync(applied with { Skip = Math.Max(0, applied.Skip - PageSize) }, CancellationToken.None));
        FilterCommand = new AsyncRelayCommand(FilterAsync, AsyncRelayCommandOptions.AllowConcurrentExecutions);
        RequestRemovalCommand = new RelayCommand(RequestRemoval);
        ConfirmRemovalCommand = new AsyncRelayCommand(ConfirmRemovalAsync);
        CancelRemovalCommand = new RelayCommand(() => AskToRemove(null));
    }

    /// <inheritdoc/>
    public ScreenId Id => ScreenId.Duplicates;

    /// <inheritdoc/>
    public string Title => localisation.Get(DuplicatesText.Title);

    /// <inheritdoc/>
    public string Glyph => localisation.Get(DuplicatesText.Glyph);

    /// <summary>A copy's file name must contain this.</summary>
    public string NameFilter { get; set; } = string.Empty;

    /// <summary>The size each copy must reach, as typed; empty for no lower bound.</summary>
    public string MinimumSize { get; set; } = string.Empty;

    /// <summary>The unit of <see cref="MinimumSize"/>.</summary>
    public SearchSizeUnit MinimumSizeUnit { get; set; } = SearchSizeUnit.MiB;

    /// <summary>The units a size can be typed in.</summary>
    public IReadOnlyList<SearchSizeUnit> Units { get; } = Enum.GetValues<SearchSizeUnit>();

    /// <summary>One dropdown of terms per category to filter by.</summary>
    public ObservableCollection<SearchCategoryFilterViewModel> Categories { get; } = [];

    /// <summary>Shows the groups matching the filters as typed, from the first page.</summary>
    public IAsyncRelayCommand FilterCommand { get; }

    /// <summary>Hint inside the name box.</summary>
    public string NameHint => localisation.Get(DuplicatesText.Name_Hint);

    /// <summary>Label of the minimum size.</summary>
    public string MinimumSizeLabel => localisation.Get(DuplicatesText.Size_Minimum);

    /// <summary>Heading of the category filter.</summary>
    public string CategoriesLabel => localisation.Get(DuplicatesText.Categories);

    /// <summary>Says that only categories with linked files are shown.</summary>
    public string CategoriesNote => localisation.Get(DuplicatesText.Categories_Note);

    /// <summary>Label of the filter button.</summary>
    public string FilterLabel => localisation.Get(DuplicatesText.Filter);

    /// <summary>The groups of the shown page.</summary>
    public ObservableCollection<DuplicateGroupViewModel> Groups { get; } = [];

    /// <summary>The size of the tiles, chosen with a slider and saved by the daemon.</summary>
    public ThumbnailSizeViewModel ThumbnailSize { get; }

    /// <summary>Label and accessible name of the thumbnail size slider.</summary>
    public string ThumbnailSizeLabel => localisation.Get(SearchText.ThumbnailSize);

    /// <summary>Completes when the thumbnails read so far have been read or abandoned.</summary>
    public Task ThumbnailsLoaded { get; private set; } = Task.CompletedTask;

    /// <summary>Why the last request failed, worded for the user. <see langword="null"/> after one that worked.</summary>
    public string? ErrorMessage
    {
        get => errorMessage;
        private set => SetProperty(ref errorMessage, value);
    }

    /// <summary>True when no group was found.</summary>
    public bool IsEmpty => total == 0;

    /// <summary>Which groups are shown, and the space every group wastes.</summary>
    public string Summary => localisation.FormatCount(
        DuplicatesText.Summary,
        total,
        ("from", culture.FormatNumber(Groups.Count == 0 ? 0 : applied.Skip + 1)),
        ("to", culture.FormatNumber(applied.Skip + Groups.Count)),
        ("total", culture.FormatNumber(total)),
        ("wasted", culture.FormatBytes(wastedBytes)));

    /// <summary>How many files were not checked because they have no hash yet, so an empty list is not taken as complete; <see langword="null"/> when every file was checked.</summary>
    public string? UnhashedText => unhashedFiles == 0 ? null : localisation.FormatCount(DuplicatesText.Unhashed, unhashedFiles, ("count", culture.FormatNumber(unhashedFiles)));

    /// <summary>True when groups follow the shown page.</summary>
    public bool CanGoNext => applied.Skip + PageSize < total;

    /// <summary>True when groups precede the shown page.</summary>
    public bool CanGoPrevious => applied.Skip > 0;

    /// <summary>Reads the shown page of groups again.</summary>
    public IAsyncRelayCommand OpenCommand { get; }

    /// <summary>Shows the next page.</summary>
    public IAsyncRelayCommand NextPageCommand { get; }

    /// <summary>Shows the previous page.</summary>
    public IAsyncRelayCommand PreviousPageCommand { get; }

    /// <summary>Label of the button that reads more copies of a group.</summary>
    public string MoreCopiesLabel => localisation.Get(DuplicatesText.MoreCopies);

    /// <summary>Label of the next page button.</summary>
    public string NextLabel => localisation.Get(DuplicatesText.Next);

    /// <summary>Label of the previous page button.</summary>
    public string PreviousLabel => localisation.Get(DuplicatesText.Previous);

    /// <summary>Text shown when no group was found.</summary>
    public string EmptyText => localisation.Get(DuplicatesText.Empty);

    /// <inheritdoc/>
    public void OnNavigatedTo(string? targetId) => OpenCommand.Execute(null);

    /// <summary>Reads the remembered tile size, the categories and whether copies can be removed here, then the shown page of groups again. A failure lands in <see cref="ErrorMessage"/>.</summary>
    /// <param name="cancellationToken">Cancelling abandons the wait and surfaces as <see cref="OperationCanceledException"/>.</param>
    public async Task OpenAsync(CancellationToken cancellationToken)
    {
        if (await QueryAsync(new GetSettings(), cancellationToken) is Ok<SettingsView, ConnectFailure> settings) ThumbnailSize.Apply(settings.Value.Values);

        var categories = await QueryAsync(new GetSearchCategories(), cancellationToken);
        await ReadRemovalSupportAsync(cancellationToken);
        if (categories is Ok<SearchCategoriesView, ConnectFailure> ok) ShowCategories(ok.Value);

        await LoadAsync(applied, cancellationToken);
        if (categories is Fail<SearchCategoriesView, ConnectFailure> fail) ErrorMessage = fail.Error.Message;
    }

    private Task FilterAsync()
    {
        if (!TryReadSize(MinimumSize, MinimumSizeUnit, out var minimum))
        {
            ErrorMessage = localisation.Get(DuplicatesText.Size_Invalid);

            return Task.CompletedTask;
        }

        return LoadAsync(applied with { Name = NameFilter.Trim(), MinimumSize = minimum, TermIds = SearchCategoryFilterViewModel.SelectedTermIds(Categories), Skip = 0 }, CancellationToken.None);
    }

    private bool TryReadSize(string text, SearchSizeUnit unit, out long? bytes)
    {
        bytes = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (!decimal.TryParse(text, NumberStyles.Number, culture.Culture, out var amount) || amount < 0) return false;

        var factor = 1L << (10 * (int)unit);
        if (amount > long.MaxValue / factor) return false;

        bytes = (long)(amount * factor);

        return true;
    }

    // A term no longer listed is dropped from the ticked terms and from the search run again.
    private void ShowCategories(SearchCategoriesView view)
    {
        var selected = SearchCategoryFilterViewModel.SelectedTermIds(Categories).ToHashSet();
        Categories.Clear();
        foreach (var category in SearchCategoryFilterViewModel.From(view, selected, culture, DescribeCategory)) Categories.Add(category);

        var listed = Categories.SelectMany(category => category.Terms).Select(term => term.Id).ToHashSet();
        applied = applied with { TermIds = [.. (applied.TermIds ?? []).Where(listed.Contains)] };
    }

    private string DescribeCategory(string name, int selected)
        => selected == 0 ? name : localisation.FormatCount(DuplicatesText.Category_Selected, selected, ("name", name), ("count", culture.FormatNumber(selected)));

    private async Task<Result<TResult, ConnectFailure>> QueryAsync<TResult>(IQuery<TResult> query, CancellationToken cancellationToken)
    {
        await using var client = createClient();

        return await client.ConnectAsync(cancellationToken).MapErrorAsync(ConnectFailure.From)
            .BindAsync(async Task<Result<TResult, ConnectFailure>> (_) => await client.QueryAsync(query, cancellationToken).MapErrorAsync(ConnectFailure.From));
    }

    // A reply that a newer request has replaced is dropped; a failure keeps the page shown.
    private async Task LoadAsync(GetDuplicateGroups query, CancellationToken cancellationToken)
    {
        var asked = ++version;
        var reply = await QueryAsync(query, cancellationToken);
        if (asked != version) return;

        switch (reply)
        {
            case Ok<DuplicateGroupsView, ConnectFailure> ok:
                applied = query;
                Show(ok.Value);
                break;
            case Fail<DuplicateGroupsView, ConnectFailure> fail:
                ErrorMessage = fail.Error.Message;
                break;
        }
    }

    private void Show(DuplicateGroupsView view)
    {
        thumbnails.Cancel();
        thumbnails.Dispose();
        thumbnails = new CancellationTokenSource();
        foreach (var row in Groups.SelectMany(group => group.Copies)) row.Thumbnail = null;
        Groups.Clear();
        foreach (var group in view.Groups) Groups.Add(new DuplicateGroupViewModel(group, Heading(group), group.Copies.Select(copy => Row(group, copy)), ShowMoreCopiesAsync));

        total = view.Total;
        wastedBytes = view.WastedBytes;
        unhashedFiles = view.UnhashedFiles;
        ErrorMessage = null;
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(UnhashedText));
        OnPropertyChanged(nameof(CanGoNext));
        OnPropertyChanged(nameof(CanGoPrevious));
        ThumbnailsLoaded = ThumbnailRows.LoadAsync(loader, [.. Groups.SelectMany(group => group.Copies)], thumbnails.Token);
    }

    private async Task ShowMoreCopiesAsync(DuplicateGroupViewModel group)
    {
        var key = group.Group;
        switch (await QueryAsync(new GetDuplicateCopies(key.AccountId, key.Size, key.Hash, group.Copies.Count, MoreCopiesSize), CancellationToken.None))
        {
            case Ok<DuplicateCopiesView, ConnectFailure> ok:
                DuplicateCopyRowViewModel[] rows = [.. ok.Value.Copies.Select(copy => Row(key, copy))];
                group.Add(rows, ok.Value.Total);
                var token = thumbnails.Token;
                var earlier = ThumbnailsLoaded;
                ThumbnailsLoaded = Task.WhenAll(earlier, ThumbnailRows.LoadAsync(loader, rows, token));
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
