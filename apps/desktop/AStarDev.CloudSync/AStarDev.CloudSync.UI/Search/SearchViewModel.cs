using System.Collections.ObjectModel;
using System.Globalization;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.UI.Connection;
using AStarDev.CloudSync.UI.Localisation;
using AStarDev.CloudSync.UI.Navigation;
using AStarDev.CloudSync.UI.Presentation;
using AStarDev.CloudSync.UI.Settings;
using AStarDev.FunctionalParadigm;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.CloudSync.UI.Search;

/// <summary>
/// The Search screen: files of every account filtered by category, name and size, ordered by name, size or category. The daemon filters, orders and pages them; the screen holds one page.
/// With thumbnails on, a local image shows a small picture read off the UI thread; every other file shows its first term. The daemon remembers the toggle.
/// </summary>
internal sealed class SearchViewModel : ViewModelBase, IScreen
{
    private const int PageSize = 100;

    private static readonly HashSet<string> imageExtensions = new([".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp"], StringComparer.OrdinalIgnoreCase);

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
    public SearchViewModel(ILocalisationService localisation, ICultureService culture, Func<IIpcClient> createClient, IThumbnailLoader loader)
    {
        this.localisation = localisation;
        this.culture = culture;
        this.createClient = createClient;
        this.loader = loader;
        OpenCommand = new AsyncRelayCommand(() => OpenAsync(CancellationToken.None), AsyncRelayCommandOptions.AllowConcurrentExecutions);
        SearchCommand = new AsyncRelayCommand(() => SearchAsync(CancellationToken.None), AsyncRelayCommandOptions.AllowConcurrentExecutions);
        NextPageCommand = new AsyncRelayCommand(() => LoadAsync(applied with { Skip = applied.Skip + PageSize }, CancellationToken.None));
        PreviousPageCommand = new AsyncRelayCommand(() => LoadAsync(applied with { Skip = Math.Max(0, applied.Skip - PageSize) }, CancellationToken.None));
        SortByNameCommand = new AsyncRelayCommand(() => SortAsync(FileSearchOrder.Name), AsyncRelayCommandOptions.AllowConcurrentExecutions);
        SortBySizeCommand = new AsyncRelayCommand(() => SortAsync(FileSearchOrder.Size), AsyncRelayCommandOptions.AllowConcurrentExecutions);
        SortByCategoryCommand = new AsyncRelayCommand(() => SortAsync(FileSearchOrder.Category), AsyncRelayCommandOptions.AllowConcurrentExecutions);
    }

    /// <inheritdoc/>
    public ScreenId Id => ScreenId.Search;

    /// <inheritdoc/>
    public string Title => localisation.Get(SearchText.Title);

    /// <inheritdoc/>
    public string Glyph => localisation.Get(SearchText.Glyph);

    /// <summary>The file name must contain this.</summary>
    public string NameFilter { get; set; } = string.Empty;

    /// <summary>The size the files must exceed, as typed; empty for no lower bound.</summary>
    public string LargerThan { get; set; } = string.Empty;

    /// <summary>The unit of <see cref="LargerThan"/>.</summary>
    public SearchSizeUnit LargerThanUnit { get; set; } = SearchSizeUnit.MB;

    /// <summary>The size the files must be under, as typed; empty for no upper bound.</summary>
    public string SmallerThan { get; set; } = string.Empty;

    /// <summary>The unit of <see cref="SmallerThan"/>.</summary>
    public SearchSizeUnit SmallerThanUnit { get; set; } = SearchSizeUnit.MB;

    /// <summary>The units a size can be typed in.</summary>
    public IReadOnlyList<SearchSizeUnit> Units { get; } = Enum.GetValues<SearchSizeUnit>();

    /// <summary>The categories to filter by.</summary>
    public ObservableCollection<SearchCategoryChoiceViewModel> Categories { get; } = [];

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

    /// <summary>Completes when the thumbnails of the shown page have been read or abandoned.</summary>
    public Task ThumbnailsLoaded { get; private set; } = Task.CompletedTask;

    /// <summary>Why the last request failed, worded for the user. <see langword="null"/> after one that worked.</summary>
    public string? ErrorMessage
    {
        get => errorMessage;
        private set => SetProperty(ref errorMessage, value);
    }

    /// <summary>True when the last search matched no file.</summary>
    public bool IsEmpty => total == 0;

    /// <summary>Which of the matching files are shown.</summary>
    public string Summary => localisation.Format(SearchText.Summary, ("from", culture.FormatNumber(Results.Count == 0 ? 0 : applied.Skip + 1)), ("to", culture.FormatNumber(applied.Skip + Results.Count)), ("total", culture.FormatNumber(total)));

    /// <summary>True when files follow the shown page.</summary>
    public bool CanGoNext => applied.Skip + PageSize < total;

    /// <summary>True when files precede the shown page.</summary>
    public bool CanGoPrevious => applied.Skip > 0;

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

    /// <summary>Label of the lower size bound.</summary>
    public string LargerThanLabel => localisation.Get(SearchText.Size_LargerThan);

    /// <summary>Label of the upper size bound.</summary>
    public string SmallerThanLabel => localisation.Get(SearchText.Size_SmallerThan);

    /// <summary>Heading of the category filter.</summary>
    public string CategoriesLabel => localisation.Get(SearchText.Categories);

    /// <summary>Label of the search button.</summary>
    public string SearchLabel => localisation.Get(SearchText.Run);

    /// <summary>Label of the thumbnail toggle.</summary>
    public string ThumbnailsLabel => localisation.Get(SearchText.Thumbnails);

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

    /// <summary>Text shown when no file matches.</summary>
    public string EmptyText => localisation.Get(SearchText.Empty);

    /// <inheritdoc/>
    public void OnNavigatedTo(string? targetId) => OpenCommand.Execute(null);

    /// <summary>Reads the remembered toggle and the categories, then runs the last search again. A failure lands in <see cref="ErrorMessage"/>.</summary>
    /// <param name="cancellationToken">Cancelling abandons the wait and surfaces as <see cref="OperationCanceledException"/>.</param>
    public async Task OpenAsync(CancellationToken cancellationToken)
    {
        switch (await QueryAsync(new GetSettings(), cancellationToken))
        {
            case Ok<SettingsView, ConnectFailure> settings:
                ApplyThumbnails(settings.Value.Values.GetValueOrDefault(SettingKeys.SearchThumbnails, "true") == "true");
                break;
        }

        var categories = await QueryAsync(new GetSearchCategories(), cancellationToken);
        if (categories is Ok<SearchCategoriesView, ConnectFailure> ok) ShowCategories(ok.Value);

        await LoadAsync(applied, cancellationToken);
        if (categories is Fail<SearchCategoriesView, ConnectFailure> fail) ErrorMessage = fail.Error.Message;
    }

    private Task SearchAsync(CancellationToken cancellationToken)
    {
        if (!TryReadSize(LargerThan, LargerThanUnit, out var larger) || !TryReadSize(SmallerThan, SmallerThanUnit, out var smaller))
        {
            ErrorMessage = localisation.Get(SearchText.Size_Invalid);

            return Task.CompletedTask;
        }

        return LoadAsync(applied with { Name = NameFilter.Trim(), LargerThan = larger, SmallerThan = smaller, CategoryIds = [.. Categories.Where(category => category.IsSelected).Select(category => category.Id)], Skip = 0 }, cancellationToken);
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
        Results.Clear();
        foreach (var file in view.Files) Results.Add(Row(file));

        total = view.Total;
        ErrorMessage = null;
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(CanGoNext));
        OnPropertyChanged(nameof(CanGoPrevious));
        StartThumbnails();
    }

    private void ShowCategories(SearchCategoriesView view)
    {
        var selected = Categories.Where(category => category.IsSelected).Select(category => category.Id).ToHashSet();
        Categories.Clear();
        foreach (var category in view.Categories) Categories.Add(new SearchCategoryChoiceViewModel(category.Id, category.Name, selected.Contains(category.Id)));
    }

    private SearchResultRowViewModel Row(FileSearchResultView file)
    {
        var name = file.Path[(file.Path.LastIndexOf('/') + 1)..];

        return new SearchResultRowViewModel
        {
            Name = name,
            Path = file.Path,
            SizeText = SizeText(file.Size),
            CategoriesText = string.Join(", ", file.Categories),
            AccountName = file.AccountName,
            TileText = file.Term ?? localisation.Get(SearchText.Tile_Generic),
            ImagePath = imageExtensions.Contains(System.IO.Path.GetExtension(name)) ? file.LocalPath : null
        };
    }

    private string SizeText(long bytes)
    {
        var (unit, factor) = bytes switch
        {
            >= 1L << 30 => (SearchSizeUnit.GB, 1L << 30),
            >= 1L << 20 => (SearchSizeUnit.MB, 1L << 20),
            _ => (SearchSizeUnit.KB, 1L << 10)
        };

        return $"{((decimal)bytes / factor).ToString("#,0.#", culture.Culture)} {unit}";
    }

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
        foreach (var row in Results) row.Thumbnail = null;
    }

    private void StartThumbnails()
    {
        if (showThumbnails) ThumbnailsLoaded = LoadThumbnailsAsync([.. Results], thumbnails.Token);
    }

    // One at a time, so a page of large photos never decodes them all at once. The token is checked rather than passed on as a failure, because leaving the page is not one.
    private async Task LoadThumbnailsAsync(SearchResultRowViewModel[] rows, CancellationToken cancellationToken)
    {
        foreach (var row in rows)
        {
            if (cancellationToken.IsCancellationRequested) return;
            if (row.ImagePath is not { } path) continue;

            var image = await loader.LoadAsync(path, CancellationToken.None);
            if (cancellationToken.IsCancellationRequested)
            {
                (image as IDisposable)?.Dispose();

                return;
            }

            row.Thumbnail = image;
        }
    }
}
