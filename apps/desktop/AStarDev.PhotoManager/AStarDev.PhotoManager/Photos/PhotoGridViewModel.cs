using System.Collections.ObjectModel;
using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.Dashboard;
using AStarDev.PhotoManager.Localisation;
using AStarDev.PhotoManager.PhotoIndex;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoManager.Photos;

/// <summary>
/// The photo grid and its full-size viewer. Photos page in from the photo index, newest taken first with the item id breaking ties and undated photos last,
/// one keyset page at a time as the grid scrolls. Thumbnails load only while a tile is in view.
/// The viewer steps through the same list, loading the next page when it reaches the end, and shows the photo's details.
/// A photo can be starred or marked never to be shown from the grid or the viewer; the favourites view lists only the starred photos, in the same order.
/// </summary>
/// <param name="database">The photo index.</param>
/// <param name="marks">Stores the favourites and the photos never to be shown.</param>
/// <param name="thumbnails">Makes and keeps the thumbnails.</param>
/// <param name="folders">Opens the folder that holds a photo.</param>
/// <param name="localisation">The texts.</param>
/// <param name="culture">Formats dates, numbers and sizes.</param>
/// <param name="images">Turns encoded image bytes into an image the view can draw.</param>
/// <param name="post">Runs an action on the UI thread.</param>
/// <param name="pageSize">How many photos one page holds.</param>
internal sealed partial class PhotoGridViewModel(
    PhotoDatabase database,
    PhotoMarkStore marks,
    ThumbnailCache thumbnails,
    IFolderOpener folders,
    LocalisationService localisation,
    CultureInfo culture,
    Func<Stream, IImage> images,
    Action<Action> post,
    int pageSize = PhotoGridViewModel.DefaultPageSize) : ObservableObject
{
    /// <summary>How many photos one page holds unless told otherwise.</summary>
    public const int DefaultPageSize = 200;

    /// <summary>The longer side of the image the viewer shows, in pixels.</summary>
    public const int ViewerEdgePixels = 2048;

    private bool migrated;
    private bool loading;
    private int generation;
    private CancellationTokenSource? viewing;

    /// <summary>The photos loaded so far, in order.</summary>
    public ObservableCollection<PhotoTile> Photos { get; } = [];

    /// <summary>Whether the index may hold photos beyond those loaded.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    public partial bool HasMore { get; private set; } = true;

    /// <summary>Whether only the favourites are listed; <see cref="RefreshCommand"/> applies a change.</summary>
    [ObservableProperty]
    public partial bool FavouritesOnly { get; set; }

    /// <summary>The photo the user picked; kept as more pages load.</summary>
    [ObservableProperty]
    public partial PhotoTile? SelectedPhoto { get; set; }

    /// <summary>The photo the viewer shows; <see langword="null"/> while the viewer is closed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsViewerOpen))]
    [NotifyCanExecuteChangedFor(nameof(NextCommand), nameof(PreviousCommand), nameof(OpenFolderCommand))]
    public partial PhotoTile? ViewedPhoto { get; private set; }

    /// <summary>The viewed photo at viewer size; <see langword="null"/> while it loads or when it cannot be decoded.</summary>
    [ObservableProperty]
    public partial IImage? ViewedImage { get; private set; }

    /// <summary>Whether the viewed photo could not be decoded, so a placeholder shows instead.</summary>
    [ObservableProperty]
    public partial bool ViewedNoPreview { get; private set; }

    /// <summary>The viewed photo's details: date taken, size, dimensions, camera, location, account and path.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<PhotoDetail> Details { get; private set; } = [];

    /// <summary>Why the photos or a folder could not be opened, or that there are no photos yet; empty otherwise.</summary>
    [ObservableProperty]
    public partial string MessageText { get; private set; } = string.Empty;

    /// <summary>Whether the viewer is open.</summary>
    public bool IsViewerOpen => ViewedPhoto is not null;

    /// <summary>Loads the thumbnail of a tile that came into view, unless it scrolls out first.</summary>
    /// <param name="tile">The tile now in view.</param>
    public Task ShowThumbnailAsync(PhotoTile tile) => tile.ShowThumbnailAsync(thumbnails, images, post);

    /// <summary>Stops loading the thumbnail of a tile that scrolled out of view and lets go of it.</summary>
    /// <param name="tile">The tile no longer in view.</param>
    public static void HideThumbnail(PhotoTile tile) => tile.Release();

    partial void OnSelectedPhotoChanged(PhotoTile? oldValue, PhotoTile? newValue)
    {
        if (oldValue is not null) oldValue.IsSelected = false;
        if (newValue is not null) newValue.IsSelected = true;
    }

    [RelayCommand]
    private async Task LoadMoreAsync(CancellationToken cancellationToken)
    {
        if (loading || !HasMore) return;

        loading = true;
        var started = generation;
        try
        {
            var page = await PageAsync(Photos.Count == 0 ? null : Photos[^1].Photo, FavouritesOnly, cancellationToken);
            if (started != generation) return;

            _ = page.Tap(
                photos =>
                {
                    foreach (var (photo, mark) in photos) Photos.Add(new PhotoTile(photo, mark));
                    HasMore = photos.Count == pageSize;
                    MessageText = Photos.Count == 0 ? localisation.Get(FavouritesOnly ? PhotoManagerText.FavouritesEmpty : PhotoManagerText.PhotosEmpty) : string.Empty;
                },
                reason => MessageText = localisation.Format(PhotoManagerText.PhotosFailed, ("reason", reason)));
            NextCommand.NotifyCanExecuteChanged();
        }
        finally
        {
            if (started == generation) loading = false;
        }
    }

    [RelayCommand]
    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        generation++;
        (loading, HasMore, SelectedPhoto) = (false, true, null);
        Close();
        foreach (var tile in Photos) tile.Release();
        Photos.Clear();
        await LoadMoreAsync(cancellationToken);
    }

    [RelayCommand]
    private void Open(PhotoTile tile)
    {
        (SelectedPhoto, ViewedPhoto) = (tile, tile);
        Details = Describe(tile.Photo);
        ShowViewedImage(tile);
    }

    [RelayCommand]
    private void Close()
    {
        viewing?.Cancel();
        (ViewedPhoto, ViewedImage, ViewedNoPreview, Details) = (null, null, false, []);
    }

    [RelayCommand]
    private async Task ToggleFavouriteAsync(PhotoTile tile, CancellationToken cancellationToken)
        => Marked(await marks.SetFavouriteAsync(tile.ItemId, !tile.IsFavourite, cancellationToken), () => tile.IsFavourite = !tile.IsFavourite);

    [RelayCommand]
    private async Task ToggleNeverShowAsync(PhotoTile tile, CancellationToken cancellationToken)
        => Marked(await marks.SetNeverShowAsync(tile.ItemId, !tile.IsNeverShown, cancellationToken), () => tile.IsNeverShown = !tile.IsNeverShown);

    private void Marked(Result<Unit, string> saved, Action change)
        => _ = saved.Tap(_ => { change(); MessageText = string.Empty; }, reason => MessageText = localisation.Format(PhotoManagerText.MarkFailed, ("reason", reason)));

    private bool CanGoNext() => ViewedPhoto is not null && (Photos.IndexOf(ViewedPhoto) < Photos.Count - 1 || HasMore);

    [RelayCommand(CanExecute = nameof(CanGoNext))]
    private async Task NextAsync(CancellationToken cancellationToken)
    {
        if (ViewedPhoto is not { } viewed) return;

        if (Photos.IndexOf(viewed) == Photos.Count - 1) await LoadMoreAsync(cancellationToken);
        var index = Photos.IndexOf(viewed);
        if (ViewedPhoto == viewed && index < Photos.Count - 1) Open(Photos[index + 1]);
    }

    private bool CanGoPrevious() => ViewedPhoto is not null && Photos.IndexOf(ViewedPhoto) > 0;

    [RelayCommand(CanExecute = nameof(CanGoPrevious))]
    private void Previous() => Open(Photos[Photos.IndexOf(ViewedPhoto!) - 1]);

    private bool CanOpenFolder() => ViewedPhoto?.Photo.LocalPath is not null;

    [RelayCommand(CanExecute = nameof(CanOpenFolder))]
    private void OpenFolder()
        => MessageText = folders.Open(Path.GetDirectoryName(ViewedPhoto!.Photo.LocalPath!)!).Match(_ => string.Empty, reason => localisation.Format(PhotoManagerText.OpenFolderFailed, ("reason", reason)));

    private void ShowViewedImage(PhotoTile tile)
    {
        viewing?.Cancel();
        viewing = new CancellationTokenSource();
        var token = viewing.Token;
        (ViewedImage, ViewedNoPreview) = (null, tile.Photo.LocalPath is null);
        if (tile.Photo.LocalPath is not { } localPath) return;

        _ = Task.Run(() =>
        {
            var image = PhotoRenderer.Render(localPath, tile.Photo.Orientation, ViewerEdgePixels).Bind(bytes => Try.Run(() => images(new MemoryStream(bytes))).Match(image => Option.Some(image), _ => Option.None<IImage>()));
            post(() =>
            {
                if (!token.IsCancellationRequested) (ViewedImage, ViewedNoPreview) = (image.ToNullable(), image is Option<IImage>.None);
            });
        }, token);
    }

    private async Task<Result<List<(Photo Photo, PhotoMark? Mark)>, string>> PageAsync(Photo? after, bool favouritesOnly, CancellationToken cancellationToken)
    {
        if (!migrated && await database.MigrateAsync(cancellationToken) is Fail<Unit, string> notMigrated) return notMigrated.Error;

        migrated = true;

        return await Try.RunAsync(async token =>
        {
            await using var context = database.CreateContext();
            var photos = context.Photos.AsNoTracking();
            if (favouritesOnly) photos = photos.Where(photo => context.PhotoMarks.Any(mark => mark.ItemId == photo.ItemId && mark.Favourite));

            // Dated photos first, then undated ones: two plain range scans over the (DateTaken, ItemId) index.
            List<Photo> page = after is { DateTaken: null } ? [] : await DatedAfter(photos, after).Take(pageSize).ToListAsync(token);
            if (page.Count < pageSize)
            {
                var undated = photos.Where(photo => photo.DateTaken == null);
                if (after is { DateTaken: null }) undated = undated.Where(photo => photo.ItemId.CompareTo(after.ItemId) > 0);
                page.AddRange(await undated.OrderBy(photo => photo.ItemId).Take(pageSize - page.Count).ToListAsync(token));
            }

            var ids = page.Select(photo => photo.ItemId).ToList();
            var found = await context.PhotoMarks.AsNoTracking().Where(mark => ids.Contains(mark.ItemId)).ToDictionaryAsync(mark => mark.ItemId, token);

            return page.ConvertAll(photo => (photo, found.GetValueOrDefault(photo.ItemId)));
        }, cancellationToken).ToResultAsync(exception => exception.Message);
    }

    private static IQueryable<Photo> DatedAfter(IQueryable<Photo> photos, Photo? after)
    {
        var dated = photos.Where(photo => photo.DateTaken != null);
        if (after is { DateTaken: { } taken }) dated = dated.Where(photo => photo.DateTaken < taken || (photo.DateTaken == taken && photo.ItemId.CompareTo(after.ItemId) > 0));

        return dated.OrderByDescending(photo => photo.DateTaken).ThenBy(photo => photo.ItemId);
    }

    private List<PhotoDetail> Describe(Photo photo)
    {
        var unknown = localisation.Get(PhotoManagerText.DetailUnknown);
        var taken = photo.DateTaken?.ToString("G", culture);
        var camera = photo.CameraModel is { } model && photo.CameraMake is { } make && !model.StartsWith(make, StringComparison.OrdinalIgnoreCase) ? $"{make} {model}" : photo.CameraModel ?? photo.CameraMake;

        return
        [
            new(localisation.Get(PhotoManagerText.DetailDateTaken), taken is null ? unknown : photo.DateTakenEstimated == true ? localisation.Format(PhotoManagerText.DetailDateEstimated, ("date", taken)) : taken),
            new(localisation.Get(PhotoManagerText.DetailSize), ByteSize.Format(photo.Size, culture)),
            new(localisation.Get(PhotoManagerText.DetailDimensions), photo is { Width: { } width, Height: { } height }
                ? localisation.Format(PhotoManagerText.DetailDimensionsValue, ("width", width.ToString("N0", culture)), ("height", height.ToString("N0", culture)))
                : unknown),
            new(localisation.Get(PhotoManagerText.DetailCamera), camera ?? unknown),
            new(localisation.Get(PhotoManagerText.DetailLocation), photo is { Latitude: { } latitude, Longitude: { } longitude }
                ? string.Join(culture.TextInfo.ListSeparator + " ", latitude.ToString("F5", culture), longitude.ToString("F5", culture))
                : unknown),
            new(localisation.Get(PhotoManagerText.DetailAccount), photo.AccountName),
            new(localisation.Get(PhotoManagerText.DetailPath), photo.LocalPath ?? photo.RelativePath)
        ];
    }
}
