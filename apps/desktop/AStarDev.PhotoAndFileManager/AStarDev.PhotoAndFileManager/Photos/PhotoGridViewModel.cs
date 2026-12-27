using System.Collections.ObjectModel;
using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoAndFileManager.Photos;

/// <summary>
/// The photo grid and its full-size viewer (see <see cref="PhotoListViewModel"/>). Photos page in from the photo index, newest taken first with the item id breaking ties and undated photos last,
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
    int pageSize = PhotoGridViewModel.DefaultPageSize) : PhotoListViewModel(marks, thumbnails, folders, localisation, culture, images, post)
{
    /// <summary>How many photos one page holds unless told otherwise.</summary>
    public const int DefaultPageSize = 200;

    private bool migrated;
    private bool loading;
    private int generation;

    /// <summary>The photos loaded so far, in order.</summary>
    public ObservableCollection<PhotoTile> Photos { get; } = [];

    /// <summary>Whether the index may hold photos beyond those loaded.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    public partial bool HasMore { get; private set; } = true;

    /// <summary>Whether only the favourites are listed; <see cref="RefreshCommand"/> applies a change.</summary>
    [ObservableProperty]
    public partial bool FavouritesOnly { get; set; }

    /// <inheritdoc/>
    protected override IList<PhotoTile> ViewerPhotos => Photos;

    /// <inheritdoc/>
    protected override bool HasMorePhotos => HasMore;

    /// <inheritdoc/>
    protected override Task LoadMorePhotosAsync(CancellationToken cancellationToken) => LoadMoreAsync(cancellationToken);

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
                    MessageText = Photos.Count == 0 ? Localisation.Get(FavouritesOnly ? PhotoManagerText.FavouritesEmpty : PhotoManagerText.PhotosEmpty) : string.Empty;
                },
                reason => MessageText = Localisation.Format(PhotoManagerText.PhotosFailed, ("reason", reason)));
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
}
