using System.Collections.ObjectModel;
using System.Globalization;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.CloudSync.UI.Settings;
using AStarDev.FunctionalParadigm;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.CloudSync.UI.Search;

/// <summary>
/// The Search screen: files of every account filtered by classification terms, name, term text and size, ordered by name, size or category. The daemon filters, orders and pages them; the screen holds one page.
/// With thumbnails on, a local image shows a small picture read off the UI thread; every other file shows its first term. The daemon remembers the toggle.
/// With <see cref="DuplicatesOnly"/> on, it shows groups of identical files instead, filtered the same way, and moves chosen copies to the trash.
/// </summary>
internal sealed partial class SearchViewModel : ViewModelBase, IScreen
{
    private const int PageSize = 100;

    private readonly ILocalisationService localisation;
    private readonly ICultureService culture;
    private readonly Func<IIpcClient> createClient;
    private readonly IThumbnailLoader loader;
    private SearchFiles applied = new(string.Empty, null, null, []);
    private CancellationTokenSource thumbnails = new();
    private int version;
    private int total;
    private bool showThumbnails = true;
    private string? errorMessage;

    /// <summary>Creates the screen with no results until it is opened.</summary>
    /// <param name="localisation">Supplies every text.</param>
    /// <param name="culture">Reads and formats the numbers.</param>
    /// <param name="createClient">Creates a fresh client per request; one client is one connection.</param>
    /// <param name="loader">Reads the thumbnails.</param>
    /// <param name="time">Times the save of a new thumbnail size.</param>
    public SearchViewModel(ILocalisationService localisation, ICultureService culture, Func<IIpcClient> createClient, IThumbnailLoader loader, TimeProvider time)
    {
        this.localisation = localisation;
        this.culture = culture;
        this.createClient = createClient;
        this.loader = loader;
        ThumbnailSize = new ThumbnailSizeViewModel(SettingKeys.SearchThumbnailSize, createClient, time, localisation, message => ErrorMessage = message);
        OpenCommand = new AsyncRelayCommand(() => OpenAsync(CancellationToken.None), AsyncRelayCommandOptions.AllowConcurrentExecutions);
        SearchCommand = new AsyncRelayCommand(() => SearchAsync(CancellationToken.None), AsyncRelayCommandOptions.AllowConcurrentExecutions);
        NextPageCommand = new AsyncRelayCommand(() => duplicatesOnly ? PageGroupsAsync(GroupPageSize) : LoadAsync(applied with { Skip = applied.Skip + PageSize }, CancellationToken.None));
        PreviousPageCommand = new AsyncRelayCommand(() => duplicatesOnly ? PageGroupsAsync(-GroupPageSize) : LoadAsync(applied with { Skip = Math.Max(0, applied.Skip - PageSize) }, CancellationToken.None));
        SortByNameCommand = new AsyncRelayCommand(() => SortAsync(FileSearchOrder.Name), () => !duplicatesOnly, AsyncRelayCommandOptions.AllowConcurrentExecutions);
        SortBySizeCommand = new AsyncRelayCommand(() => SortAsync(FileSearchOrder.Size), () => !duplicatesOnly, AsyncRelayCommandOptions.AllowConcurrentExecutions);
        SortByCategoryCommand = new AsyncRelayCommand(() => SortAsync(FileSearchOrder.Category), () => !duplicatesOnly, AsyncRelayCommandOptions.AllowConcurrentExecutions);
        RequestRemovalCommand = new RelayCommand(RequestRemoval);
        ConfirmRemovalCommand = new AsyncRelayCommand(ConfirmRemovalAsync);
        CancelRemovalCommand = new RelayCommand(() => AskToRemove(null));
    }

    /// <inheritdoc/>
    public ScreenId Id => ScreenId.Search;

    /// <inheritdoc/>
    public string Title => localisation.Get(SearchText.Title);

    /// <inheritdoc/>
    public string Glyph => localisation.Get(SearchText.Glyph);

    /// <summary>The file name must contain this.</summary>
    public string NameFilter { get; set; } = string.Empty;

    /// <summary>The text of a term the file is classified by must contain this.</summary>
    public string TermFilter { get; set; } = string.Empty;

    /// <summary>The size the files must exceed, as typed; empty for no lower bound.</summary>
    public string LargerThan { get; set; } = string.Empty;

    /// <summary>The unit of <see cref="LargerThan"/>.</summary>
    public SearchSizeUnit LargerThanUnit { get; set; } = SearchSizeUnit.MiB;

    /// <summary>The size the files must be under, as typed; empty for no upper bound.</summary>
    public string SmallerThan { get; set; } = string.Empty;

    /// <summary>The unit of <see cref="SmallerThan"/>.</summary>
    public SearchSizeUnit SmallerThanUnit { get; set; } = SearchSizeUnit.MiB;

    /// <summary>The units a size can be typed in.</summary>
    public IReadOnlyList<SearchSizeUnit> Units { get; } = Enum.GetValues<SearchSizeUnit>();

    /// <summary>One dropdown of terms per category to filter by.</summary>
    public ObservableCollection<SearchCategoryFilterViewModel> Categories { get; } = [];

    /// <summary>The files of the shown page.</summary>
    public ObservableCollection<SearchResultRowViewModel> Results { get; } = [];

    /// <summary>Whether rows show a thumbnail tile. Changing it is saved by the daemon.</summary>
    public bool ShowThumbnails
    {
        get => showThumbnails;
        set
        {
            if (ApplyThumbnails(value)) _ = SaveThumbnailsAsync(value);
        }
    }

    /// <summary>The size of the tiles, chosen with a slider and saved by the daemon.</summary>
    public ThumbnailSizeViewModel ThumbnailSize { get; }

    /// <summary>Completes when the thumbnails of the shown page have been read or abandoned.</summary>
    public Task ThumbnailsLoaded { get; private set; } = Task.CompletedTask;

    /// <summary>Why the last request failed, worded for the user. <see langword="null"/> after one that worked.</summary>
    public string? ErrorMessage
    {
        get => errorMessage;
        private set => SetProperty(ref errorMessage, value);
    }

    /// <summary>True when the last search matched no file, or no group in duplicate mode.</summary>
    public bool IsEmpty => (duplicatesOnly ? groupTotal : total) == 0;

    /// <summary>Which of the matching files are shown; in duplicate mode, which groups and the space every group wastes.</summary>
    public string Summary => duplicatesOnly ? GroupSummary : localisation.FormatCount(SearchText.Summary, total, ("from", culture.FormatNumber(Results.Count == 0 ? 0 : applied.Skip + 1)), ("to", culture.FormatNumber(applied.Skip + Results.Count)), ("total", culture.FormatNumber(total)));

    /// <summary>True when files, or groups in duplicate mode, follow the shown page.</summary>
    public bool CanGoNext => duplicatesOnly ? appliedGroups.Skip + GroupPageSize < groupTotal : applied.Skip + PageSize < total;

    /// <summary>True when files, or groups in duplicate mode, precede the shown page.</summary>
    public bool CanGoPrevious => duplicatesOnly ? appliedGroups.Skip > 0 : applied.Skip > 0;

    /// <summary>Reads the remembered toggle and the categories, then runs the search again.</summary>
    public IAsyncRelayCommand OpenCommand { get; }

    /// <summary>Runs a search with the filters as typed, from the first page.</summary>
    public IAsyncRelayCommand SearchCommand { get; }

    /// <summary>Shows the next page.</summary>
    public IAsyncRelayCommand NextPageCommand { get; }

    /// <summary>Shows the previous page.</summary>
    public IAsyncRelayCommand PreviousPageCommand { get; }

    /// <summary>Orders by name; choosing it again reverses the order.</summary>
    public IAsyncRelayCommand SortByNameCommand { get; }

    /// <summary>Orders by size; choosing it again reverses the order.</summary>
    public IAsyncRelayCommand SortBySizeCommand { get; }

    /// <summary>Orders by category; choosing it again reverses the order.</summary>
    public IAsyncRelayCommand SortByCategoryCommand { get; }

    /// <summary>Hint inside the name box.</summary>
    public string NameHint => localisation.Get(SearchText.Name_Hint);

    /// <summary>Hint inside the term box.</summary>
    public string TermHint => localisation.Get(SearchText.Term_Hint);

    /// <summary>Label of the lower size bound.</summary>
    public string LargerThanLabel => localisation.Get(SearchText.Size_LargerThan);

    /// <summary>Label of the upper size bound.</summary>
    public string SmallerThanLabel => localisation.Get(SearchText.Size_SmallerThan);

    /// <summary>Heading of the category filter.</summary>
    public string CategoriesLabel => localisation.Get(SearchText.Categories);

    /// <summary>Says that only categories with linked files are shown.</summary>
    public string CategoriesNote => localisation.Get(SearchText.Categories_Note);

    /// <summary>Label of the search button.</summary>
    public string SearchLabel => localisation.Get(SearchText.Run);

    /// <summary>Label of the thumbnail toggle.</summary>
    public string ThumbnailsLabel => localisation.Get(SearchText.Thumbnails);

    /// <summary>Label and accessible name of the thumbnail size slider.</summary>
    public string ThumbnailSizeLabel => localisation.Get(SearchText.ThumbnailSize);

    /// <summary>Label of the sort by name button.</summary>
    public string SortNameLabel => localisation.Get(SearchText.Sort_Name);

    /// <summary>Label of the sort by size button.</summary>
    public string SortSizeLabel => localisation.Get(SearchText.Sort_Size);

    /// <summary>Label of the sort by category button.</summary>
    public string SortCategoryLabel => localisation.Get(SearchText.Sort_Category);

    /// <summary>Label of the next page button.</summary>
    public string NextLabel => localisation.Get(SearchText.Next);

    /// <summary>Label of the previous page button.</summary>
    public string PreviousLabel => localisation.Get(SearchText.Previous);

    /// <summary>Text shown when no file, or no group in duplicate mode, matches.</summary>
    public string EmptyText => localisation.Get(duplicatesOnly ? DuplicatesText.Empty : SearchText.Empty);

    /// <inheritdoc/>
    public void OnNavigatedTo(string? targetId) => OpenCommand.Execute(null);

    /// <summary>Reads the remembered toggle, tile size, the categories and whether copies can be removed here, then runs the last search again. A failure lands in <see cref="ErrorMessage"/>.</summary>
    /// <param name="cancellationToken">Cancelling abandons the wait and surfaces as <see cref="OperationCanceledException"/>.</param>
    public async Task OpenAsync(CancellationToken cancellationToken)
    {
        switch (await QueryAsync(new GetSettings(), cancellationToken))
        {
            case Ok<SettingsView, ConnectFailure> settings:
                ApplyThumbnails(settings.Value.Values.GetValueOrDefault(SettingKeys.SearchThumbnails, "true") == "true");
                ThumbnailSize.Apply(settings.Value.Values);
                break;
        }

        var categories = await QueryAsync(new GetSearchCategories(), cancellationToken);
        await ReadRemovalSupportAsync(cancellationToken);
        if (categories is Ok<SearchCategoriesView, ConnectFailure> ok) ShowCategories(ok.Value);

        await (duplicatesOnly ? LoadGroupsAsync(appliedGroups, cancellationToken) : LoadAsync(applied, cancellationToken));
        if (categories is Fail<SearchCategoriesView, ConnectFailure> fail) ErrorMessage = fail.Error.Message;
    }

    private Task SearchAsync(CancellationToken cancellationToken)
    {
        if (!TryReadSize(LargerThan, LargerThanUnit, out var larger) || !TryReadSize(SmallerThan, SmallerThanUnit, out var smaller))
        {
            ErrorMessage = localisation.Get(SearchText.Size_Invalid);

            return Task.CompletedTask;
        }

        if (duplicatesOnly) return SearchGroupsAsync(larger, smaller, cancellationToken);

        return LoadAsync(applied with { Name = NameFilter.Trim(), Term = TermFilter.Trim(), LargerThan = larger, SmallerThan = smaller, TermIds = SearchCategoryFilterViewModel.SelectedTermIds(Categories), Skip = 0 }, cancellationToken);
    }

    private Task SortAsync(FileSearchOrder order)
        => LoadAsync(applied with { Sort = order, Descending = applied.Sort == order && !applied.Descending, Skip = 0 }, CancellationToken.None);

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

    private async Task<Result<TResult, ConnectFailure>> QueryAsync<TResult>(IQuery<TResult> query, CancellationToken cancellationToken)
    {
        await using var client = createClient();

        return await client.ConnectAsync(cancellationToken).MapErrorAsync(ConnectFailure.From)
            .BindAsync(async Task<Result<TResult, ConnectFailure>> (_) => await client.QueryAsync(query, cancellationToken).MapErrorAsync(ConnectFailure.From));
    }

    // A reply that a newer request has replaced is dropped; a failure keeps the page shown.
    private async Task LoadAsync(SearchFiles query, CancellationToken cancellationToken)
    {
        var asked = ++version;
        var reply = await QueryAsync(query, cancellationToken);
        if (asked != version) return;

        switch (reply)
        {
            case Ok<FileSearchView, ConnectFailure> ok:
                applied = query;
                Show(ok.Value);
                break;
            case Fail<FileSearchView, ConnectFailure> fail:
                ErrorMessage = fail.Error.Message;
                break;
        }
    }

    private void Show(FileSearchView view)
    {
        ClearThumbnails();
        Groups.Clear();
        Results.Clear();
        foreach (var file in view.Files) Results.Add(Row(file));

        total = view.Total;
        ShowPage();
    }

    private void ShowPage()
    {
        ErrorMessage = null;
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(UnhashedText));
        OnPropertyChanged(nameof(CanGoNext));
        OnPropertyChanged(nameof(CanGoPrevious));
        StartThumbnails();
    }

    // A term no longer listed is dropped from the ticked terms and from the search run again.
    private void ShowCategories(SearchCategoriesView view)
    {
        var selected = SearchCategoryFilterViewModel.SelectedTermIds(Categories).ToHashSet();
        Categories.Clear();
        foreach (var category in SearchCategoryFilterViewModel.From(view, selected, culture, DescribeCategory)) Categories.Add(category);

        var listed = Categories.SelectMany(category => category.Terms).Select(term => term.Id).ToHashSet();
        applied = applied with { TermIds = [.. applied.TermIds.Where(listed.Contains)] };
        appliedGroups = appliedGroups with { TermIds = [.. (appliedGroups.TermIds ?? []).Where(listed.Contains)] };
    }

    private string DescribeCategory(string name, int selected)
        => selected == 0 ? name : localisation.FormatCount(SearchText.Category_Selected, selected, ("name", name), ("count", culture.FormatNumber(selected)));

    private SearchResultRowViewModel Row(FileSearchResultView file)
    {
        var name = file.Path[(file.Path.LastIndexOf('/') + 1)..];

        return new SearchResultRowViewModel
        {
            Name = name,
            Path = file.Path,
            SizeText = culture.FormatBytes(file.Size),
            CategoriesText = string.Join(", ", file.Categories),
            AccountName = file.AccountName,
            TileText = file.Term ?? localisation.Get(SearchText.Tile_Generic),
            ImagePath = ThumbnailRows.ImagePath(name, file.LocalPath)
        };
    }

    // Only one of the two is filled: showing one mode's page clears the other.
    private IEnumerable<SearchResultRowViewModel> Rows => Results.Concat(Groups.SelectMany(group => group.Copies));

    private bool ApplyThumbnails(bool value)
    {
        if (!SetProperty(ref showThumbnails, value, nameof(ShowThumbnails))) return false;

        ClearThumbnails();
        StartThumbnails();

        return true;
    }

    private async Task SaveThumbnailsAsync(bool value)
    {
        await using var client = createClient();
        var saved = await client.ConnectAsync(CancellationToken.None).MapErrorAsync(ConnectFailure.From)
            .BindAsync(async Task<Result<CommandResult, ConnectFailure>> (_) => await client.SendAsync(new SetSetting(SettingKeys.SearchThumbnails, value ? "true" : "false"), CancellationToken.None).MapErrorAsync(ConnectFailure.From));
        switch (saved)
        {
            case Ok<CommandResult, ConnectFailure> ok when ok.Value.Outcome != CommandOutcome.Accepted:
                ErrorMessage = ok.Value.Message ?? localisation.Get(SearchText.Thumbnails_NotSaved);
                break;
            case Fail<CommandResult, ConnectFailure> fail:
                ErrorMessage = fail.Error.Message;
                break;
        }
    }

    private void ClearThumbnails()
    {
        thumbnails.Cancel();
        thumbnails.Dispose();
        thumbnails = new CancellationTokenSource();
        foreach (var row in Rows) row.Thumbnail = null;
    }

    private void StartThumbnails()
    {
        if (showThumbnails) ThumbnailsLoaded = ThumbnailRows.LoadAsync(loader, [.. Rows], thumbnails.Token);
    }
}
