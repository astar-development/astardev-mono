using System.Collections.ObjectModel;
using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Application;
using AStarDev.PhotoAndFileManager.Dashboard;
using AStarDev.PhotoAndFileManager.Export;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Photos;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.PhotoAndFileManager.Albums;

/// <summary>A person to choose for a rule.</summary>
/// <param name="Id">The person; none for anyone.</param>
/// <param name="Name">What the list shows.</param>
internal sealed record PersonOption(Guid? Id, string Name);

/// <summary>An album as the list shows it.</summary>
/// <param name="summary">The album.</param>
/// <param name="countText">How many photos it holds, ready to show.</param>
internal sealed class AlbumRowViewModel(AlbumSummary summary, string countText)
{
    /// <summary>The album.</summary>
    public AlbumSummary Summary { get; } = summary;

    /// <summary>Its name.</summary>
    public string Name => Summary.Name;

    /// <summary>How many photos it holds.</summary>
    public string CountText { get; } = countText;

    /// <summary>Its newest photo; none when it is empty.</summary>
    public PhotoTile? Cover { get; } = summary.Cover is { } cover ? new PhotoTile(cover) : null;
}

/// <summary>
/// The albums screen: the albums with cover and count, a rule editor, and the open album's photos in a grid with the viewer and its slideshow.
/// A search or the photos picked on the timeline can be saved as an album from their screens.
/// </summary>
/// <param name="store">Keeps the albums.</param>
/// <param name="exporter">Exports the open album.</param>
/// <param name="folderPicker">Asks where to export to.</param>
/// <param name="email">Shares the open album by email.</param>
/// <param name="marks">Keeps favourites and never-show marks.</param>
/// <param name="thumbnails">Makes and keeps the thumbnails.</param>
/// <param name="folders">Opens a photo's folder.</param>
/// <param name="localisation">The texts.</param>
/// <param name="culture">Formats numbers.</param>
/// <param name="images">Turns encoded image bytes into an image the view can draw.</param>
/// <param name="post">Runs an action on the UI thread.</param>
/// <param name="pageSize">How many photos one page holds.</param>
internal sealed partial class AlbumsViewModel(
    AlbumStore store,
    PhotoExporter exporter,
    IFolderPicker folderPicker,
    EmailShare email,
    PhotoMarkStore marks,
    ThumbnailCache thumbnails,
    IFolderOpener folders,
    LocalisationService localisation,
    CultureInfo culture,
    Func<Stream, IImage> images,
    Action<Action> post,
    int pageSize = AlbumsViewModel.DefaultPageSize) : PhotoListViewModel(marks, thumbnails, folders, localisation, culture, images, post)
{
    /// <summary>How many photos one page holds unless told otherwise.</summary>
    public const int DefaultPageSize = 200;

    private readonly PersonOption anyone = new(null, localisation.Get(PhotoManagerText.AlbumsAnyone));
    private readonly AccountOption allAccounts = new(null, localisation.Get(PhotoManagerText.AllAccounts));
    // The page being read; opening another album drops it, so its photos never land in that album.
    private object? loading;
    private CancellationTokenSource? exporting;
    private EmailDraft? pendingEmail;

    /// <summary>The albums, by name.</summary>
    public ObservableCollection<AlbumRowViewModel> Albums { get; } = [];

    /// <summary>The album open; none while a new album is being made.</summary>
    [ObservableProperty]
    public partial AlbumRowViewModel? SelectedAlbum { get; set; }

    /// <summary>The open album's photos loaded so far, newest first.</summary>
    public ObservableCollection<PhotoTile> Photos { get; } = [];

    /// <summary>Whether the open album may have photos beyond those loaded.</summary>
    [ObservableProperty]
    public partial bool HasMore { get; private set; }

    /// <summary>The album's name.</summary>
    [ObservableProperty]
    public partial string EditName { get; set; } = string.Empty;

    /// <summary>Taken on or after this day.</summary>
    [ObservableProperty]
    public partial DateTime? EditFrom { get; set; }

    /// <summary>Taken on or before this day.</summary>
    [ObservableProperty]
    public partial DateTime? EditTo { get; set; }

    /// <summary>Taken on today's day and month.</summary>
    [ObservableProperty]
    public partial bool EditOnThisDay { get; set; }

    /// <summary>A town, region or country.</summary>
    [ObservableProperty]
    public partial string EditPlace { get; set; } = string.Empty;

    /// <summary>The people to choose from, anyone first.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<PersonOption> People { get; private set; } = [];

    /// <summary>A person in the photo.</summary>
    [ObservableProperty]
    public partial PersonOption? EditPerson { get; set; }

    /// <summary>A category the photo is tagged in.</summary>
    [ObservableProperty]
    public partial string EditCategory { get; set; } = string.Empty;

    /// <summary>Only starred photos.</summary>
    [ObservableProperty]
    public partial bool EditFavouritesOnly { get; set; }

    /// <summary>Text in the camera make or model.</summary>
    [ObservableProperty]
    public partial string EditCamera { get; set; } = string.Empty;

    /// <summary>The accounts to choose from, all accounts first.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<AccountOption> Accounts { get; private set; } = [];

    /// <summary>The account holding the photo.</summary>
    [ObservableProperty]
    public partial AccountOption? EditAccount { get; set; }

    /// <summary>At least this many megapixels.</summary>
    [ObservableProperty]
    public partial decimal? EditMinimumMegapixels { get; set; }

    /// <summary>Leave out screenshots and files on the clean-up list.</summary>
    [ObservableProperty]
    public partial bool EditNotClutter { get; set; }

    /// <summary>Text in the file name or folder.</summary>
    [ObservableProperty]
    public partial string EditText { get; set; } = string.Empty;

    /// <summary>The long edges offered for resized exports, in pixels; any other can be typed.</summary>
    public IReadOnlyList<int> ExportSizes { get; } = [2048, 1080];

    /// <summary>Exports the originals rather than resized JPEGs.</summary>
    [ObservableProperty]
    public partial bool ExportOriginals { get; set; }

    /// <summary>The long edge of resized exports, in pixels.</summary>
    [ObservableProperty]
    public partial decimal? ExportLongEdge { get; set; } = 2048;

    /// <summary>The JPEG quality of resized exports, 1 to 100.</summary>
    [ObservableProperty]
    public partial decimal? ExportQuality { get; set; } = 90;

    /// <summary>Removes location and camera data.</summary>
    [ObservableProperty]
    public partial bool ExportStrip { get; set; } = true;

    /// <summary>Names files by when they were taken.</summary>
    [ObservableProperty]
    public partial bool ExportRename { get; set; }

    /// <summary>Keeps the folders under the account root.</summary>
    [ObservableProperty]
    public partial bool ExportKeepFolders { get; set; }

    /// <summary>Writes one zip rather than loose files.</summary>
    [ObservableProperty]
    public partial bool ExportZip { get; set; }

    /// <summary>Whether an export is running.</summary>
    [ObservableProperty]
    public partial bool IsExporting { get; private set; }

    /// <summary>How far the export has got, or what it wrote.</summary>
    [ObservableProperty]
    public partial string ExportText { get; private set; } = string.Empty;

    /// <summary>The photos the last export skipped, with why.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> ExportSkipped { get; private set; } = [];

    /// <summary>Whether an email draft is too big and waits for the user to send it anyway.</summary>
    [ObservableProperty]
    public partial bool IsEmailWaiting { get; private set; }

    /// <summary>Reports export progress; tests replace it to report straight away.</summary>
    internal Func<Action<ExportProgress>, IProgress<ExportProgress>> ProgressFactory { get; set; } = report => new Progress<ExportProgress>(report);

    /// <inheritdoc/>
    protected override IList<PhotoTile> ViewerPhotos => Photos;

    /// <inheritdoc/>
    protected override bool HasMorePhotos => HasMore;

    private AlbumRules EditedRules => new(
        From: EditFrom is { } from ? DateOnly.FromDateTime(from) : null,
        To: EditTo is { } to ? DateOnly.FromDateTime(to) : null,
        OnThisDay: EditOnThisDay,
        Place: Blank(EditPlace),
        PersonId: EditPerson?.Id,
        Category: Blank(EditCategory),
        FavouritesOnly: EditFavouritesOnly,
        Camera: Blank(EditCamera),
        AccountId: EditAccount?.Id,
        MinimumMegapixels: EditMinimumMegapixels is { } megapixels ? (double)megapixels : null,
        NotClutter: EditNotClutter,
        EventId: SelectedAlbum?.Summary.Rules.EventId,
        TripId: SelectedAlbum?.Summary.Rules.TripId,
        TermId: SelectedAlbum?.Summary.Rules.TermId,
        Text: Blank(EditText));

    /// <inheritdoc/>
    protected override Task LoadMorePhotosAsync(CancellationToken cancellationToken) => LoadMoreAsync();

    /// <summary>Reads the albums, people and accounts again, keeping the open album open.</summary>
    // Takes no token: a second refresh would cancel the first, which then throws on the UI thread.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task RefreshAsync()
    {
        var open = SelectedAlbum?.Summary.Id;
        _ = (await store.PeopleAsync(CancellationToken.None)).Tap(people => People = [anyone, .. people.Select(person => new PersonOption(person.Id, person.Name))]);
        _ = (await store.AccountsAsync(CancellationToken.None)).Tap(accounts => Accounts = [allAccounts, .. accounts]);
        var read = await store.ListAsync(CancellationToken.None);
        foreach (var album in Albums) album.Cover?.Release();
        Albums.Clear();
        _ = read.Tap(
            albums =>
            {
                foreach (var album in albums)
                {
                    Albums.Add(new AlbumRowViewModel(album, Localisation.Format(PhotoManagerText.EventsPhotoCount, ("count", album.Count.ToString("N0", Culture)))));
                }

                MessageText = Albums.Count == 0 ? Localisation.Get(PhotoManagerText.AlbumsEmpty) : string.Empty;
            },
            Failed);
        SelectedAlbum = Albums.FirstOrDefault(album => album.Summary.Id == open);
        if (SelectedAlbum is null) ShowRules(new AlbumRules(), string.Empty);
    }

    // Takes no token, for the same reason.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task LoadMoreAsync()
    {
        if (loading is not null || !HasMore || SelectedAlbum is not { } album) return;

        var page = loading = new object();
        try
        {
            _ = (await store.PhotosAsync(album.Summary.Id, Photos.Count, pageSize, CancellationToken.None)).Tap(
                photos =>
                {
                    if (loading != page) return;

                    foreach (var photo in photos) Photos.Add(new PhotoTile(photo));
                    HasMore = photos.Count == pageSize;
                },
                Failed);
        }
        finally
        {
            if (loading == page) loading = null;
        }
    }

    /// <summary>Clears the editor for a new album.</summary>
    [RelayCommand]
    private void NewAlbum() => SelectedAlbum = null;

    /// <summary>Saves the editor: a new album, or the open one's name and rules.</summary>
    [RelayCommand]
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        var name = string.IsNullOrWhiteSpace(EditName) ? Localisation.Get(PhotoManagerText.AlbumsUntitled) : EditName;
        if (SelectedAlbum is { } album)
        {
            if (await store.UpdateAsync(album.Summary.Id, name, EditedRules, cancellationToken) is Fail<Unit, string> failed) Failed(failed.Error);
            else await RefreshAsync();

            return;
        }

        await CreateAsync(name, EditedRules, [], cancellationToken);
    }

    /// <summary>Deletes the open album; its photos are untouched.</summary>
    [RelayCommand]
    private async Task DeleteAsync(CancellationToken cancellationToken)
    {
        if (SelectedAlbum is not { } album) return;

        SelectedAlbum = null;
        if (await store.DeleteAsync(album.Summary.Id, cancellationToken) is Fail<Unit, string> failed) Failed(failed.Error);
        else await RefreshAsync();
    }

    /// <summary>Leaves the selected photo out of the open album, whatever its rules say.</summary>
    [RelayCommand]
    private async Task RemovePhotoAsync(CancellationToken cancellationToken)
    {
        if (SelectedAlbum is not { } album || SelectedPhoto is not { } photo) return;

        if (await store.SetIncludedAsync(album.Summary.Id, [photo.ItemId], false, cancellationToken) is Fail<Unit, string> failed)
        {
            Failed(failed.Error);
            return;
        }

        photo.Release();
        _ = Photos.Remove(photo);
        SelectedPhoto = null;
    }

    /// <summary>Saves a search, or the photos picked on the timeline, as a new album and opens it.</summary>
    /// <param name="source">The screen whose view becomes the album.</param>
    [RelayCommand]
    private async Task SaveAsAlbumAsync(IAlbumSource source, CancellationToken cancellationToken)
    {
        if (!source.AlbumRules.Any && source.AlbumItems.Count == 0)
        {
            MessageText = Localisation.Get(PhotoManagerText.AlbumsNothingToSave);
            return;
        }

        await CreateAsync(source.AlbumName, source.AlbumRules, source.AlbumItems, cancellationToken);
    }

    /// <summary>Sets the long edge of resized exports to one of <see cref="ExportSizes"/>.</summary>
    /// <param name="edge">The long edge, in pixels.</param>
    [RelayCommand]
    private void SetExportSize(int edge) => (ExportLongEdge, ExportOriginals) = (edge, false);

    /// <summary>Asks where to, then exports the open album's photos with the options chosen.</summary>
    [RelayCommand]
    private async Task ExportAsync(CancellationToken cancellationToken)
    {
        if (IsExporting) return;

        ExportText = string.Empty;
        if (SelectedAlbum is not { Summary.Count: > 0 } album)
        {
            ExportText = Localisation.Get(PhotoManagerText.ExportNothing);
            return;
        }

        if (await folderPicker.PickFolderAsync(Localisation.Get(PhotoManagerText.ExportPickFolder), cancellationToken) is not { } destination) return;

        exporting = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        (IsExporting, ExportSkipped, ExportText) = (true, [], string.Empty);
        try
        {
            ExportText = await ExportToAsync(album, destination, exporting.Token);
        }
        catch (OperationCanceledException)
        {
            ExportText = Localisation.Get(PhotoManagerText.ExportCancelled);
        }
        finally
        {
            (IsExporting, exporting) = (false, null);
        }
    }

    /// <summary>Stops the export; a zip being written is removed, loose files already written stay.</summary>
    [RelayCommand]
    private void CancelExport() => exporting?.Cancel();

    /// <summary>Exports the open album with the options chosen and opens the email client with the files attached; asks first when they total more than 20 MB.</summary>
    [RelayCommand]
    private async Task EmailAsync(CancellationToken cancellationToken)
    {
        (pendingEmail, IsEmailWaiting, ExportSkipped, ExportText) = (null, false, [], string.Empty);
        if (SelectedAlbum is not { Summary.Count: > 0 } album || await store.PhotosAsync(album.Summary.Id, 0, int.MaxValue, cancellationToken) is not Ok<IReadOnlyList<Photo>, string> photos)
        {
            ExportText = Localisation.Get(PhotoManagerText.ExportNothing);
            return;
        }

        switch (await email.PrepareAsync(photos.Value, album.Name, Options(string.Empty, null), cancellationToken))
        {
            case Fail<EmailDraft, string> failed:
                ExportText = Localisation.Format(PhotoManagerText.ExportFailed, ("reason", failed.Error));
                return;
            case Ok<EmailDraft, string> { Value: var draft }:
                ExportSkipped = [.. draft.Skipped.Select(skip => Localisation.Format(PhotoManagerText.ExportSkipped, ("path", skip.Path), ("reason", skip.Reason)))];
                if (!draft.TooBig)
                {
                    await SendEmailAsync(draft, cancellationToken);
                    return;
                }

                (pendingEmail, IsEmailWaiting) = (draft, true);
                ExportText = Localisation.Format(PhotoManagerText.EmailTooBig, ("size", Size(draft.Bytes)));
                return;
        }
    }

    /// <summary>Opens the email client with the waiting draft, too big as it is.</summary>
    [RelayCommand]
    private async Task SendEmailAnywayAsync(CancellationToken cancellationToken)
    {
        if (pendingEmail is not { } draft) return;

        (pendingEmail, IsEmailWaiting) = (null, false);
        await SendEmailAsync(draft, cancellationToken);
    }

    private async Task SendEmailAsync(EmailDraft draft, CancellationToken cancellationToken)
        => ExportText = (await email.SendAsync(draft, cancellationToken)).Match(
            _ => Localisation.Format(PhotoManagerText.EmailOpened, ("count", draft.Files.Count), ("size", Size(draft.Bytes))),
            reason => Localisation.Format(PhotoManagerText.EmailFailed, ("reason", reason)));

    private ExportOptions Options(string destination, string? zipName) => new(
        destination,
        ZipName: zipName,
        LongEdge: ExportOriginals ? null : (int)(ExportLongEdge ?? 2048),
        Quality: (int)(ExportQuality ?? 90),
        StripMetadata: ExportStrip,
        RenameByDate: ExportRename,
        KeepFolders: ExportKeepFolders);

    private async Task<string> ExportToAsync(AlbumRowViewModel album, string destination, CancellationToken cancellationToken)
    {
        if (await store.PhotosAsync(album.Summary.Id, 0, int.MaxValue, cancellationToken) is not Ok<IReadOnlyList<Photo>, string> photos)
        {
            return Localisation.Get(PhotoManagerText.ExportNothing);
        }

        var options = Options(destination, ExportZip ? album.Name : null);
        var progress = ProgressFactory(done => ExportText = Localisation.Format(PhotoManagerText.ExportProgress, ("done", done.Done), ("total", done.Total)));

        return (await exporter.ExportAsync(photos.Value, options, progress, cancellationToken)).Match(
            result =>
            {
                ExportSkipped = [.. result.Skipped.Select(skip => Localisation.Format(PhotoManagerText.ExportSkipped, ("path", skip.Path), ("reason", skip.Reason)))];

                return Localisation.Format(PhotoManagerText.ExportDone, ("written", result.Written.Count), ("size", Size(result.Bytes)), ("skipped", result.Skipped.Count));
            },
            reason => Localisation.Format(PhotoManagerText.ExportFailed, ("reason", reason)));
    }

    private string Size(long bytes) => bytes >= 1024 * 1024 ? $"{(bytes / 1024d / 1024d).ToString("N1", Culture)} MB" : $"{(bytes / 1024d).ToString("N0", Culture)} KB";

    partial void OnSelectedAlbumChanged(AlbumRowViewModel? value)
    {
        Close();
        foreach (var photo in Photos) photo.Release();
        Photos.Clear();
        (HasMore, loading) = (value is not null, null);
        ShowRules(value?.Summary.Rules ?? new AlbumRules(), value?.Name ?? string.Empty);
        if (value is not null) LoadMoreCommand.Execute(null);
    }

    private async Task CreateAsync(string name, AlbumRules rules, IReadOnlyCollection<Guid> items, CancellationToken cancellationToken)
    {
        switch (await store.CreateAsync(name, rules, items, cancellationToken))
        {
            case Ok<long, string> created:
                SelectedAlbum = null;
                await RefreshAsync();
                SelectedAlbum = Albums.FirstOrDefault(album => album.Summary.Id == created.Value);
                break;
            case Fail<long, string> failed:
                Failed(failed.Error);
                break;
        }
    }

    private void ShowRules(AlbumRules rules, string name)
    {
        (EditName, EditFrom, EditTo, EditOnThisDay, EditPlace) = (name, rules.From?.ToDateTime(TimeOnly.MinValue), rules.To?.ToDateTime(TimeOnly.MinValue), rules.OnThisDay, rules.Place ?? string.Empty);
        (EditCategory, EditFavouritesOnly, EditCamera, EditNotClutter, EditText) = (rules.Category ?? string.Empty, rules.FavouritesOnly, rules.Camera ?? string.Empty, rules.NotClutter, rules.Text ?? string.Empty);
        EditMinimumMegapixels = rules.MinimumMegapixels is { } megapixels ? (decimal)megapixels : null;
        EditPerson = People.FirstOrDefault(person => person.Id == rules.PersonId) ?? People.FirstOrDefault();
        EditAccount = Accounts.FirstOrDefault(account => account.Id == rules.AccountId) ?? Accounts.FirstOrDefault();
    }

    private void Failed(string reason) => MessageText = Localisation.Format(PhotoManagerText.AlbumsFailed, ("reason", reason));

    private static string? Blank(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
