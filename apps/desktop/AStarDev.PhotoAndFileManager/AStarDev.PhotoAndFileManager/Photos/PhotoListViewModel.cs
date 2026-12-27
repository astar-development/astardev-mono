using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Dashboard;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.PhotoAndFileManager.Photos;

/// <summary>
/// Photo tiles with the full-size viewer over them, shared by the photo grid and the memories view. The viewer steps through <see cref="ViewerPhotos"/>,
/// asking for more when it reaches the end, and shows the photo's details. A photo can be starred or marked never to be shown from a tile or the viewer.
/// </summary>
/// <param name="marks">Stores the favourites and the photos never to be shown.</param>
/// <param name="thumbnails">Makes and keeps the thumbnails.</param>
/// <param name="folders">Opens the folder that holds a photo.</param>
/// <param name="localisation">The texts.</param>
/// <param name="culture">Formats dates, numbers and sizes.</param>
/// <param name="images">Turns encoded image bytes into an image the view can draw.</param>
/// <param name="post">Runs an action on the UI thread.</param>
internal abstract partial class PhotoListViewModel(
    PhotoMarkStore marks,
    ThumbnailCache thumbnails,
    IFolderOpener folders,
    LocalisationService localisation,
    CultureInfo culture,
    Func<Stream, IImage> images,
    Action<Action> post) : ObservableObject
{
    /// <summary>The longer side of the image the viewer shows, in pixels.</summary>
    public const int ViewerEdgePixels = 2048;

    /// <summary>How long a slideshow shows each photo.</summary>
    public static readonly TimeSpan SlideshowInterval = TimeSpan.FromSeconds(5);

    private CancellationTokenSource? viewing;
    private CancellationTokenSource? slideshow;

    /// <summary>The photo the user picked; kept as more photos load.</summary>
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

    /// <summary>Why the photos, a mark or a folder could not be loaded, saved or opened, or that there are no photos; empty otherwise.</summary>
    [ObservableProperty]
    public partial string MessageText { get; protected set; } = string.Empty;

    /// <summary>Whether the viewer is open.</summary>
    public bool IsViewerOpen => ViewedPhoto is not null;

    /// <summary>Whether the viewer moves to the next photo by itself every <see cref="SlideshowInterval"/>.</summary>
    [ObservableProperty]
    public partial bool IsSlideshowRunning { get; private set; }

    /// <summary>Drives the slideshow; tests replace it.</summary>
    internal TimeProvider SlideshowClock { get; set; } = TimeProvider.System;

    /// <summary>The slideshow loop, while it runs; tests await it.</summary>
    internal Task Slideshow { get; private set; } = Task.CompletedTask;

    /// <summary>The texts.</summary>
    protected LocalisationService Localisation => localisation;

    /// <summary>Formats dates, numbers and sizes.</summary>
    protected CultureInfo Culture => culture;

    /// <summary>Stores the favourites and the photos never to be shown.</summary>
    protected PhotoMarkStore Marks => marks;

    /// <summary>The photos the viewer steps through, in order.</summary>
    protected abstract IList<PhotoTile> ViewerPhotos { get; }

    /// <summary>Whether more photos may follow the last of <see cref="ViewerPhotos"/>.</summary>
    protected virtual bool HasMorePhotos => false;

    /// <summary>Loads the photos that follow the last of <see cref="ViewerPhotos"/>, when <see cref="HasMorePhotos"/>.</summary>
    protected virtual Task LoadMorePhotosAsync(CancellationToken cancellationToken) => Task.CompletedTask;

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

    /// <summary>Lets a derived screen take a click on a tile, such as to pick it rather than open it.</summary>
    /// <param name="tile">The tile clicked.</param>
    /// <returns>Whether the click was taken, so the viewer stays closed.</returns>
    protected virtual bool Pick(PhotoTile tile) => false;

    [RelayCommand]
    private void Open(PhotoTile tile)
    {
        if (Pick(tile)) return;

        (SelectedPhoto, ViewedPhoto) = (tile, tile);
        Details = Describe(tile.Photo);
        ShowViewedImage(tile);
    }

    /// <summary>Closes the viewer.</summary>
    [RelayCommand]
    protected void Close()
    {
        StopSlideshow();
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

    /// <summary>Starts the slideshow from the photo viewed, or stops it; it stops by itself after the last photo.</summary>
    [RelayCommand]
    private void ToggleSlideshow()
    {
        if (IsSlideshowRunning)
        {
            StopSlideshow();
            return;
        }

        if (ViewedPhoto is null) return;

        slideshow = new CancellationTokenSource();
        IsSlideshowRunning = true;
        Slideshow = RunSlideshowAsync(slideshow.Token);
    }

    private async Task RunSlideshowAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                await Task.Delay(SlideshowInterval, SlideshowClock, cancellationToken);
                if (!CanGoNext())
                {
                    StopSlideshow();
                    return;
                }

                await NextAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Stopped by the user or by closing the viewer.
        }
    }

    private void StopSlideshow()
    {
        slideshow?.Cancel();
        (slideshow, IsSlideshowRunning) = (null, false);
    }

    private bool CanGoNext() => ViewedPhoto is not null && (ViewerPhotos.IndexOf(ViewedPhoto) < ViewerPhotos.Count - 1 || HasMorePhotos);

    [RelayCommand(CanExecute = nameof(CanGoNext))]
    private async Task NextAsync(CancellationToken cancellationToken)
    {
        if (ViewedPhoto is not { } viewed) return;

        if (ViewerPhotos.IndexOf(viewed) == ViewerPhotos.Count - 1) await LoadMorePhotosAsync(cancellationToken);
        var index = ViewerPhotos.IndexOf(viewed);
        if (ViewedPhoto == viewed && index < ViewerPhotos.Count - 1) Open(ViewerPhotos[index + 1]);
    }

    private bool CanGoPrevious() => ViewedPhoto is not null && ViewerPhotos.IndexOf(ViewedPhoto) > 0;

    [RelayCommand(CanExecute = nameof(CanGoPrevious))]
    private void Previous() => Open(ViewerPhotos[ViewerPhotos.IndexOf(ViewedPhoto!) - 1]);

    private bool CanOpenFolder() => ViewedPhoto?.Photo.LocalPath is not null;

    [RelayCommand(CanExecute = nameof(CanOpenFolder))]
    private void OpenFolder() => OpenFolderOf(ViewedPhoto!.Photo.LocalPath!);

    /// <summary>Opens the folder that holds a file, or says why it could not.</summary>
    /// <param name="localPath">The file's absolute path.</param>
    protected void OpenFolderOf(string localPath)
        => MessageText = folders.Open(Path.GetDirectoryName(localPath)!).Match(_ => string.Empty, reason => localisation.Format(PhotoManagerText.OpenFolderFailed, ("reason", reason)));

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

    private List<PhotoDetail> Describe(Photo photo)
    {
        var unknown = localisation.Get(PhotoManagerText.DetailUnknown);
        var taken = (photo.DateOverride ?? photo.DateTaken)?.ToString("G", culture);
        var camera = photo.CameraModel is { } model && photo.CameraMake is { } make && !model.StartsWith(make, StringComparison.OrdinalIgnoreCase) ? $"{make} {model}" : photo.CameraModel ?? photo.CameraMake;

        return
        [
            new(localisation.Get(PhotoManagerText.DetailDateTaken), taken is null ? unknown : photo is { DateOverride: null, DateTakenEstimated: true } ? localisation.Format(PhotoManagerText.DetailDateEstimated, ("date", taken)) : taken),
            new(localisation.Get(PhotoManagerText.DetailSize), ByteSize.Format(photo.Size, culture)),
            new(localisation.Get(PhotoManagerText.DetailDimensions), photo is { Width: { } width, Height: { } height }
                ? localisation.Format(PhotoManagerText.DetailDimensionsValue, ("width", width.ToString("N0", culture)), ("height", height.ToString("N0", culture)))
                : unknown),
            new(localisation.Get(PhotoManagerText.DetailCamera), camera ?? unknown),
            new(localisation.Get(PhotoManagerText.DetailPlace), photo.Country is null
                ? unknown
                : string.Join(", ", new[] { photo.Town, photo.Region, photo.Country }.Where(name => !string.IsNullOrEmpty(name)))),
            new(localisation.Get(PhotoManagerText.DetailLocation), photo is { Latitude: { } latitude, Longitude: { } longitude }
                ? string.Join(culture.TextInfo.ListSeparator + " ", latitude.ToString("F5", culture), longitude.ToString("F5", culture))
                : unknown),
            new(localisation.Get(PhotoManagerText.DetailAccount), photo.AccountName),
            new(localisation.Get(PhotoManagerText.DetailPath), photo.LocalPath ?? photo.RelativePath)
        ];
    }
}
