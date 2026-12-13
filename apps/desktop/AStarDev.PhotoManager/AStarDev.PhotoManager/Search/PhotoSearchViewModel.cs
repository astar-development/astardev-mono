using System.Collections.ObjectModel;
using System.Globalization;
using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.Albums;
using AStarDev.PhotoManager.Daemon;
using AStarDev.PhotoManager.Dashboard;
using AStarDev.PhotoManager.Localisation;
using AStarDev.PhotoManager.PhotoIndex;
using AStarDev.PhotoManager.Photos;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoManager.Search;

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

/// <summary>
/// Finds photos through CloudSync's file search, with the same filters and matching as CloudSync's Search screen: name words, term text, one term per category, account and images only (on by default).
/// The date taken is known only to the photo index, so a date range keeps the results whose indexed photo was taken in it, reading on through CloudSync's pages until a page is filled.
/// Results show in the photo grid, open in the shared viewer and can be starred from either.
/// </summary>
/// <param name="create">Creates a client for the CloudSync Daemon; one per search.</param>
/// <param name="database">The photo index, for the date taken and details of each result.</param>
/// <param name="marks">Stores the favourites and the photos never to be shown.</param>
/// <param name="thumbnails">Makes and keeps the thumbnails.</param>
/// <param name="folders">Opens the folder that holds a photo.</param>
/// <param name="localisation">The texts.</param>
/// <param name="culture">Formats counts and dates.</param>
/// <param name="images">Turns encoded image bytes into an image the view can draw.</param>
/// <param name="post">Runs an action on the UI thread.</param>
/// <param name="pageSize">How many results one CloudSync page holds; CloudSync returns at most 100.</param>
internal sealed partial class PhotoSearchViewModel(
    Func<IIpcClient> create,
    PhotoDatabase database,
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

    // With a date range most results may be dropped; this bounds the pages read for one load, so a scroll asks for more.
    private const int MaxPagesPerLoad = 10;

    private SearchFiles applied = new(string.Empty, null, null, []);
    private (DateTime From, DateTime Before)? appliedTaken;
    private int total;
    private bool loading;
    private int generation;

    /// <summary>The photos found so far, in CloudSync's order.</summary>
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

    /// <summary>Every account, after one entry for all of them.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<AccountOption> Accounts { get; private set; } = [];

    /// <summary>The account searched; the first entry searches every account.</summary>
    [ObservableProperty]
    public partial AccountOption? SelectedAccount { get; set; }

    /// <summary>One dropdown per category that has terms linked to files.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<SearchCategoryOption> Categories { get; private set; } = [];

    /// <summary>Whether CloudSync has more results than those read.</summary>
    [ObservableProperty]
    public partial bool HasMore { get; private set; }

    /// <summary>How many files match; empty before a search.</summary>
    [ObservableProperty]
    public partial string SummaryText { get; private set; } = string.Empty;

    /// <inheritdoc/>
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

    protected override IList<PhotoTile> ViewerPhotos => Photos;

    /// <inheritdoc/>
    protected override bool HasMorePhotos => HasMore;

    /// <inheritdoc/>
    protected override Task LoadMorePhotosAsync(CancellationToken cancellationToken) => LoadMoreAsync(cancellationToken);

    /// <summary>Reads the accounts and the categories, keeping the choices still listed.</summary>
    [RelayCommand]
    private async Task StartAsync(CancellationToken cancellationToken)
    {
        if (await DaemonConnection.OpenAsync(create, cancellationToken) is not Ok<IIpcClient, IpcError> connected)
        {
            MessageText = Localisation.Get(PhotoManagerText.Unavailable);
            return;
        }

        await using var client = connected.Value;
        if (await client.QueryAsync(new GetAccounts(), cancellationToken) is Ok<AccountsView, IpcError> accounts) ShowAccounts(accounts.Value);
        if (await client.QueryAsync(new GetSearchCategories(), cancellationToken) is Ok<SearchCategoriesView, IpcError> categories) ShowCategories(categories.Value);
    }

    /// <summary>Searches with the filters as set, from the first result.</summary>
    [RelayCommand]
    private async Task SearchAsync(CancellationToken cancellationToken)
    {
        var query = new SearchFiles(NameFilter.Trim(), null, null, [.. Categories.Select(category => category.SelectedTerm.Id).OfType<Guid>()], Term: TermFilter.Trim(), Take: pageSize,
            AccountId: SelectedAccount?.Id, ImagesOnly: ImagesOnly, IncludeFolders: IncludeFolders, TermInsideWords: TermInsideWords);
        var taken = TakenFrom is null && TakenTo is null ? ((DateTime, DateTime)?)null : ((TakenFrom ?? DateTime.MinValue).Date, TakenTo?.Date.AddDays(1) ?? DateTime.MaxValue);
        var started = ++generation;
        loading = true;
        try
        {
            if (await ReadAsync(query, taken, cancellationToken) is not { } found || started != generation) return;

            (applied, appliedTaken) = (query, taken);
            Close();
            SelectedPhoto = null;
            foreach (var tile in Photos) tile.Release();
            Photos.Clear();
            Show(found);
        }
        finally
        {
            if (started == generation) loading = false;
        }
    }

    [RelayCommand]
    private async Task LoadMoreAsync(CancellationToken cancellationToken)
    {
        if (loading || !HasMore) return;

        loading = true;
        var started = generation;
        try
        {
            if (await ReadAsync(applied, appliedTaken, cancellationToken) is { } found && started == generation) Show(found);
        }
        finally
        {
            if (started == generation) loading = false;
        }
    }

    // Reads CloudSync's pages from the applied skip until a page of photos is found, the results run out or the page limit is reached; null after a failure, which is shown.
    private async Task<(SearchFiles Next, int Total, List<PhotoTile> Tiles)?> ReadAsync(SearchFiles query, (DateTime From, DateTime Before)? taken, CancellationToken cancellationToken)
    {
        if (await DaemonConnection.OpenAsync(create, cancellationToken) is not Ok<IIpcClient, IpcError> connected)
        {
            MessageText = Localisation.Get(PhotoManagerText.Unavailable);
            return null;
        }

        await using var client = connected.Value;
        List<PhotoTile> tiles = [];
        var count = 0;
        for (var pages = 0; pages < MaxPagesPerLoad && tiles.Count < pageSize; pages++)
        {
            switch (await client.QueryAsync(query, cancellationToken))
            {
                case Ok<FileSearchView, IpcError> page:
                    count = page.Value.Total;
                    query = query with { Skip = query.Skip + page.Value.Files.Count };
                    if (await TilesAsync(page.Value.Files, taken, cancellationToken) is not { } read) return null;

                    tiles.AddRange(read);
                    if (page.Value.Files.Count == 0 || query.Skip >= count) return (query, count, tiles);

                    break;
                case Fail<FileSearchView, IpcError> failed:
                    MessageText = Localisation.Format(PhotoManagerText.SearchFailed, ("reason", Reason(failed.Error)));
                    return null;
            }
        }

        return (query, count, tiles);
    }

    private void Show((SearchFiles Next, int Total, List<PhotoTile> Tiles) found)
    {
        (applied, total) = (found.Next, found.Total);
        foreach (var tile in found.Tiles) Photos.Add(tile);
        HasMore = applied.Skip < total;
        SummaryText = appliedTaken is null ? Localisation.Format(PhotoManagerText.SearchSummary, ("count", total.ToString("N0", Culture))) : Localisation.Get(PhotoManagerText.SearchSummaryTaken);
        MessageText = Photos.Count == 0 && !HasMore ? Localisation.Get(PhotoManagerText.SearchEmpty) : string.Empty;
        NextCommand.NotifyCanExecuteChanged();
    }

    // A result the photo index holds shows its indexed row, with the date taken; one it does not yet hold shows what CloudSync said, and is left out by a date range.
    private async Task<List<PhotoTile>?> TilesAsync(IReadOnlyList<FileSearchResultView> files, (DateTime From, DateTime Before)? taken, CancellationToken cancellationToken)
    {
        if (await database.MigrateAsync(cancellationToken) is Fail<Unit, string> notMigrated)
        {
            MessageText = Localisation.Format(PhotoManagerText.SearchFailed, ("reason", notMigrated.Error));
            return null;
        }

        var read = await Try.RunAsync<List<PhotoTile>>(async token =>
        {
            var ids = files.Select(file => file.ItemId).ToList();
            await using var context = database.CreateContext();
            var indexed = await context.Photos.AsNoTracking().Where(photo => ids.Contains(photo.ItemId)).ToDictionaryAsync(photo => photo.ItemId, token);
            var found = await context.PhotoMarks.AsNoTracking().Where(mark => ids.Contains(mark.ItemId)).ToDictionaryAsync(mark => mark.ItemId, token);

            return files.Select(file => indexed.GetValueOrDefault(file.ItemId) ?? FromResult(file))
                .Where(photo => taken is not { } range || (photo.DateTaken is { } when && when >= range.From && when < range.Before))
                .Select(photo => new PhotoTile(photo, found.GetValueOrDefault(photo.ItemId)))
                .ToList();
        }, cancellationToken).ToResultAsync(exception => exception.Message);

        if (read is Ok<List<PhotoTile>, string> tiles) return tiles.Value;

        MessageText = Localisation.Format(PhotoManagerText.SearchFailed, ("reason", ((Fail<List<PhotoTile>, string>)read).Error));

        return null;
    }

    private static Photo FromResult(FileSearchResultView file)
        => new() { ItemId = file.ItemId, AccountName = file.AccountName, RelativePath = file.Path, LocalPath = file.LocalPath, Size = file.Size, Categories = [.. file.Categories] };

    private void ShowAccounts(AccountsView view)
    {
        var chosen = SelectedAccount?.Id;
        List<AccountOption> options = [new(null, Localisation.Get(PhotoManagerText.AllAccounts)), .. view.Accounts.OrderBy(account => account.DisplayName, StringComparer.OrdinalIgnoreCase).Select(account => new AccountOption(account.Id, account.DisplayName))];
        Accounts = options;
        SelectedAccount = options.FirstOrDefault(option => option.Id == chosen) ?? options[0];
    }

    private void ShowCategories(SearchCategoriesView view)
    {
        var chosen = Categories.Select(category => category.SelectedTerm.Id).OfType<Guid>().ToHashSet();
        var any = new SearchTermOption(null, Localisation.Get(PhotoManagerText.SearchAnyTerm));
        Categories = [.. view.Categories.Select(category =>
        {
            var option = new SearchCategoryOption(category.Name, [any, .. category.Terms.Select(term => new SearchTermOption(term.Id, $"{term.Text} ({term.FileCount.ToString("N0", Culture)})"))]);
            option.SelectedTerm = option.Terms.FirstOrDefault(term => term.Id is { } id && chosen.Contains(id)) ?? any;

            return option;
        })];
    }

    private string Reason(IpcError error) => error switch
    {
        HandlerFailed failed => failed.Message,
        ConnectionFailed failed => failed.Reason,
        ConnectionLost lost => lost.Reason,
        _ => Localisation.Get(PhotoManagerText.Unavailable)
    };
}
