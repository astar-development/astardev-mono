using System.Collections.ObjectModel;
using System.Globalization;
using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Albums;
using AStarDev.PhotoAndFileManager.Dashboard;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Photos;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.PhotoAndFileManager.Search;

/// <summary>One choice of a category dropdown: a term, or any term.</summary>
/// <param name="Id">The term; <see langword="null"/> for any term.</param>
/// <param name="Text">The text shown, with the term's file count.</param>
internal sealed record SearchTermOption(Guid? Id, string Text)
{
    /// <summary>Returns <see cref="Text"/>, which the dropdown shows.</summary>
    public override string ToString() => Text;
}

/// <summary>One category's dropdown of terms.</summary>
/// <param name="name">The category's name.</param>
/// <param name="terms">Any term first, then the category's terms.</param>
internal sealed partial class SearchCategoryOption(string name, IReadOnlyList<SearchTermOption> terms) : ObservableObject
{
    /// <summary>The category's name.</summary>
    public string Name { get; } = name;

    /// <summary>Any term first, then the category's terms.</summary>
    public IReadOnlyList<SearchTermOption> Terms { get; } = terms;

    /// <summary>The chosen term; the first entry matches any term.</summary>
    [ObservableProperty]
    public partial SearchTermOption SelectedTerm { get; set; } = terms[0];
}

/// <summary>One choice of the order dropdown.</summary>
/// <param name="Sort">What the files are ordered by.</param>
/// <param name="Text">The text shown.</param>
internal sealed record SearchOrderOption(FileSearchSort Sort, string Text)
{
    /// <summary>Returns <see cref="Text"/>, which the dropdown shows.</summary>
    public override string ToString() => Text;
}

/// <summary>The unit a size is typed in, in steps of 1,000 as sizes are shown.</summary>
internal enum SearchSizeUnit
{
    /// <summary>1,000 bytes.</summary>
    KB = 1_000,

    /// <summary>1,000 KB.</summary>
    MB = 1_000_000,

    /// <summary>1,000 MB.</summary>
    GB = 1_000_000_000
}

/// <summary>
/// Finds files by name words, term text, one term per category, account, size, modified date and date taken, for photos only unless told otherwise.
/// Photos and videos show in the photo grid, open in the shared viewer and can be starred from either; any other file shows its type and opens its folder.
/// </summary>
/// <param name="source">Finds the files.</param>
/// <param name="marks">Stores the favourites and the photos never to be shown.</param>
/// <param name="thumbnails">Makes and keeps the thumbnails.</param>
/// <param name="folders">Opens the folder that holds a photo.</param>
/// <param name="localisation">The texts.</param>
/// <param name="culture">Formats counts and dates.</param>
/// <param name="images">Turns encoded image bytes into an image the view can draw.</param>
/// <param name="post">Runs an action on the UI thread.</param>
/// <param name="pageSize">How many results one page holds; CloudSync returns at most 100.</param>
internal sealed partial class PhotoSearchViewModel(
    IFileSearch source,
    PhotoMarkStore marks,
    ThumbnailCache thumbnails,
    IFolderOpener folders,
    LocalisationService localisation,
    CultureInfo culture,
    Func<Stream, IImage> images,
    Action<Action> post,
    int pageSize = PhotoSearchViewModel.DefaultPageSize) : PhotoListViewModel(marks, thumbnails, folders, localisation, culture, images, post), IAlbumSource
{
    /// <summary>How many results one page holds unless told otherwise.</summary>
    public const int DefaultPageSize = 100;

    private FileSearchCriteria? applied;
    private int nextSkip;
    private bool loading;
    private int generation;

    /// <summary>The files found so far, in the chosen order.</summary>
    public ObservableCollection<PhotoTile> Photos { get; } = [];

    /// <summary>Every word must appear in the file name, or its path with <see cref="IncludeFolders"/>.</summary>
    [ObservableProperty]
    public partial string NameFilter { get; set; } = string.Empty;

    /// <summary>A term of the file must hold this, as whole words unless <see cref="TermInsideWords"/>.</summary>
    [ObservableProperty]
    public partial string TermFilter { get; set; } = string.Empty;

    /// <summary>Whether the name words are also looked for in folder names.</summary>
    [ObservableProperty]
    public partial bool IncludeFolders { get; set; }

    /// <summary>Whether the term text may match inside a word.</summary>
    [ObservableProperty]
    public partial bool TermInsideWords { get; set; }

    /// <summary>Whether only image files are found; on by default.</summary>
    [ObservableProperty]
    public partial bool ImagesOnly { get; set; } = true;

    /// <summary>The first day the photo was taken on; <see langword="null"/> for no lower bound.</summary>
    [ObservableProperty]
    public partial DateTime? TakenFrom { get; set; }

    /// <summary>The last day the photo was taken on; <see langword="null"/> for no upper bound.</summary>
    [ObservableProperty]
    public partial DateTime? TakenTo { get; set; }

    /// <summary>The smallest size, as typed; empty for no lower bound.</summary>
    [ObservableProperty]
    public partial string SmallestSize { get; set; } = string.Empty;

    /// <summary>The unit of <see cref="SmallestSize"/>.</summary>
    [ObservableProperty]
    public partial SearchSizeUnit SmallestUnit { get; set; } = SearchSizeUnit.MB;

    /// <summary>The largest size, as typed; empty for no upper bound.</summary>
    [ObservableProperty]
    public partial string LargestSize { get; set; } = string.Empty;

    /// <summary>The unit of <see cref="LargestSize"/>.</summary>
    [ObservableProperty]
    public partial SearchSizeUnit LargestUnit { get; set; } = SearchSizeUnit.MB;

    /// <summary>The units a size can be typed in.</summary>
    public IReadOnlyList<SearchSizeUnit> Units { get; } = Enum.GetValues<SearchSizeUnit>();

    /// <summary>The first day the file was modified on; <see langword="null"/> for no lower bound.</summary>
    [ObservableProperty]
    public partial DateTime? ModifiedFrom { get; set; }

    /// <summary>The last day the file was modified on; <see langword="null"/> for no upper bound.</summary>
    [ObservableProperty]
    public partial DateTime? ModifiedTo { get; set; }

    /// <summary>The orders to choose from.</summary>
    public IReadOnlyList<SearchOrderOption> Orders { get; } = [.. Enum.GetValues<FileSearchSort>().Select(sort => new SearchOrderOption(sort, localisation.Get(sort switch
    {
        FileSearchSort.Size => PhotoManagerText.SearchOrderSize,
        FileSearchSort.Modified => PhotoManagerText.SearchOrderModified,
        FileSearchSort.Category => PhotoManagerText.SearchOrderCategory,
        _ => PhotoManagerText.SearchOrderName
    })))];

    /// <summary>What the files are ordered by; a change orders the files already found again.</summary>
    public SearchOrderOption SelectedOrder
    {
        get => field ??= Orders[0];
        // The dropdown sets null while it is being torn down.
        set
        {
            if (value is not null && SetProperty(ref field, value)) ReorderCommand.Execute(null);
        }
    }

    /// <summary>Whether the order is reversed; a change orders the files already found again.</summary>
    [ObservableProperty]
    public partial bool Descending { get; set; }

    /// <summary>Every account, after one entry for all of them.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<AccountOption> Accounts { get; private set; } = [];

    /// <summary>The account searched; the first entry searches every account.</summary>
    [ObservableProperty]
    public partial AccountOption? SelectedAccount { get; set; }

    /// <summary>One dropdown per category that has terms linked to files.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<SearchCategoryOption> Categories { get; private set; } = [];

    /// <summary>Whether there may be more results than those read.</summary>
    [ObservableProperty]
    public partial bool HasMore { get; private set; }

    /// <summary>How many files match; empty before a search.</summary>
    [ObservableProperty]
    public partial string SummaryText { get; private set; } = string.Empty;

    /// <inheritdoc/>
    public string AlbumName => string.IsNullOrWhiteSpace(NameFilter) ? Localisation.Get(PhotoManagerText.AlbumsSavedSearch) : NameFilter.Trim();

    /// <inheritdoc/>
    /// <remarks>The name becomes a file name or folder rule, the dates a date range, the account an account rule and the first term picked a term rule; free term text has no rule.</remarks>
    public AlbumRules AlbumRules => new(
        From: TakenFrom is { } from ? DateOnly.FromDateTime(from) : null,
        To: TakenTo is { } to ? DateOnly.FromDateTime(to) : null,
        TermId: Categories.Select(category => category.SelectedTerm.Id).FirstOrDefault(id => id is not null),
        AccountId: SelectedAccount?.Id,
        Text: string.IsNullOrWhiteSpace(NameFilter) ? null : NameFilter.Trim());

    /// <inheritdoc/>
    public IReadOnlyList<Guid> AlbumItems => [];

    /// <inheritdoc/>
    protected override IList<PhotoTile> ViewerPhotos => [.. Photos.Where(tile => tile.IsPhoto)];

    /// <inheritdoc/>
    protected override bool HasMorePhotos => HasMore;

    /// <inheritdoc/>
    protected override Task LoadMorePhotosAsync(CancellationToken cancellationToken) => LoadMoreAsync(cancellationToken);

    partial void OnDescendingChanged(bool value) => ReorderCommand.Execute(null);

    /// <summary>Opens the folder of a file the viewer cannot show.</summary>
    protected override bool Pick(PhotoTile tile)
    {
        if (tile.IsPhoto) return false;

        SelectedPhoto = tile;
        if (tile.Photo.LocalPath is { } localPath) OpenFolderOf(localPath);
        else MessageText = Localisation.Get(PhotoManagerText.SearchNotOnDisk);

        return true;
    }

    /// <summary>Reads the accounts and the categories, keeping the choices still listed.</summary>
    // Takes no token: a second opening would cancel the first, which then throws on the UI thread.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task StartAsync()
        => _ = (await source.OptionsAsync(CancellationToken.None)).Tap(options =>
        {
            ShowAccounts(options.Accounts);
            ShowCategories(options.Categories);
        }, message => MessageText = message);

    /// <summary>Searches with the filters as set, from the first result; a size that is not a number is refused.</summary>
    [RelayCommand]
    private async Task SearchAsync(CancellationToken cancellationToken)
    {
        if (!TryReadSize(SmallestSize, SmallestUnit, decimal.Ceiling, out var smallest) || !TryReadSize(LargestSize, LargestUnit, decimal.Floor, out var largest))
        {
            MessageText = Localisation.Get(PhotoManagerText.SearchSizeInvalid);
            return;
        }

        await RunAsync(new FileSearchCriteria(NameFilter.Trim(), TermFilter.Trim(), IncludeFolders, TermInsideWords, ImagesOnly, SelectedAccount?.Id, smallest, largest,
            Midnight(ModifiedFrom), Midnight(ModifiedTo?.AddDays(1)), TakenFrom?.Date, TakenTo?.Date.AddDays(1), SelectedOrder.Sort, Descending)
        {
            TermIds = [.. Categories.Select(category => category.SelectedTerm.Id).OfType<Guid>()]
        }, cancellationToken);
    }

    // Keeps the filters of the search that was run, not those changed since. Takes no token: a second change would cancel the first, which then throws on the UI thread.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task ReorderAsync()
        => applied is { } last ? RunAsync(last with { Sort = SelectedOrder.Sort, Descending = Descending }, CancellationToken.None) : Task.CompletedTask;

    private async Task RunAsync(FileSearchCriteria criteria, CancellationToken cancellationToken)
    {
        var started = ++generation;
        loading = true;
        try
        {
            var read = await source.SearchAsync(criteria, 0, pageSize, cancellationToken);
            if (started != generation) return;

            _ = read.Tap(page =>
            {
                applied = criteria;
                Close();
                SelectedPhoto = null;
                foreach (var tile in Photos) tile.Release();
                Photos.Clear();
                Show(page);
            }, message => MessageText = message);
        }
        finally
        {
            if (started == generation) loading = false;
        }
    }

    [RelayCommand]
    private async Task LoadMoreAsync(CancellationToken cancellationToken)
    {
        if (loading || !HasMore || applied is null) return;

        loading = true;
        var started = generation;
        try
        {
            var read = await source.SearchAsync(applied, nextSkip, pageSize, cancellationToken);
            if (started == generation) _ = read.Tap(Show, message => MessageText = message);
        }
        finally
        {
            if (started == generation) loading = false;
        }
    }

    private void Show(FileSearchPage page)
    {
        nextSkip = page.NextSkip;
        foreach (var file in page.Files) Photos.Add(Tile(file));
        HasMore = page.HasMore;
        SummaryText = Localisation.Format(PhotoManagerText.SearchSummary, ("count", page.Total.ToString("N0", Culture)));
        MessageText = Photos.Count == 0 && !HasMore ? Localisation.Get(PhotoManagerText.SearchEmpty) : string.Empty;
        NextCommand.NotifyCanExecuteChanged();
    }

    private PhotoTile Tile(FoundFile file)
    {
        var photo = file.Photo;
        var extension = Path.GetExtension(photo.RelativePath).TrimStart('.');
        string[] lines = [Path.GetFileName(photo.RelativePath), photo.RelativePath, $"{ByteSize.Format(photo.Size, Culture)} · {photo.AccountName}", string.Join(", ", file.Categories)];

        return new PhotoTile(photo, file.Mark)
        {
            OtherType = photo.Kind != FileKind.Other ? null : extension.Length == 0 ? Localisation.Get(PhotoManagerText.NoExtension) : extension.ToUpper(Culture),
            Caption = string.Join('\n', lines.Where(line => line.Length > 0))
        };
    }

    private bool TryReadSize(string text, SearchSizeUnit unit, Func<decimal, decimal> round, out long? bytes)
    {
        bytes = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        // No sign and no thousands separator, so "1.5" typed where the comma is the decimal separator is refused, not read as 15.
        if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, Culture, out var value) || value > long.MaxValue / (long)unit) return false;

        bytes = (long)round(value * (long)unit);

        return true;
    }

    private static DateTimeOffset? Midnight(DateTime? day) => day is { } local ? new DateTimeOffset(DateTime.SpecifyKind(local.Date, DateTimeKind.Local)) : null;

    private void ShowAccounts(IReadOnlyList<AccountOption> accounts)
    {
        var chosen = SelectedAccount?.Id;
        List<AccountOption> options = [new(null, Localisation.Get(PhotoManagerText.AllAccounts)), .. accounts];
        Accounts = options;
        SelectedAccount = options.FirstOrDefault(option => option.Id == chosen) ?? options[0];
    }

    private void ShowCategories(IReadOnlyList<SearchCategoryView> categories)
    {
        var chosen = Categories.Select(category => category.SelectedTerm.Id).OfType<Guid>().ToHashSet();
        var any = new SearchTermOption(null, Localisation.Get(PhotoManagerText.SearchAnyTerm));
        Categories = [.. categories.Select(category =>
        {
            var option = new SearchCategoryOption(category.Name, [any, .. category.Terms.Select(term => new SearchTermOption(term.Id, $"{term.Text} ({term.FileCount.ToString("N0", Culture)})"))]);
            option.SelectedTerm = option.Terms.FirstOrDefault(term => term.Id is { } id && chosen.Contains(id)) ?? any;

            return option;
        })];
    }
}
