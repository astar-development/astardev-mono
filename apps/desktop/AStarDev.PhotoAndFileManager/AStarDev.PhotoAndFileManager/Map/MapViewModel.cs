using System.Collections.ObjectModel;
using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Dashboard;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Photos;
using AStarDev.PhotoAndFileManager.Timeline;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoAndFileManager.Map;

/// <summary>Where the map keeps OpenStreetMap's tiles on disk and how much it may keep.</summary>
/// <param name="Folder">The tile folder; see <see cref="TileCache.DefaultPath"/>.</param>
/// <param name="CapacityBytes">The most the folder may hold; trimmed each time the map opens.</param>
internal sealed record MapTiles(string Folder, long CapacityBytes);

/// <summary>An area drawn on the map, in degrees.</summary>
/// <param name="South">The southern edge's latitude.</param>
/// <param name="West">The western edge's longitude.</param>
/// <param name="North">The northern edge's latitude.</param>
/// <param name="East">The eastern edge's longitude.</param>
internal sealed record MapBox(double South, double West, double North, double East)
{
    /// <summary>Whether a point lies in the box, edges included.</summary>
    /// <param name="point">The photo's position.</param>
    /// <returns>
    /// <see langword="true"/> when it does.
    /// shortcut: a box across the antimeridian (west edge east of the east edge) holds nothing; split it in two if photos near 180° need boxing.
    /// </returns>
    public bool Holds(MapPoint point) => point.Latitude >= South && point.Latitude <= North && point.Longitude >= West && point.Longitude <= East;
}

/// <summary>
/// The map: every photo with a GPS position as clustered markers over OpenStreetMap, with how many photos have no position so an empty area is not mistaken for one without photos.
/// A cluster, or a box drawn on the map, lists its photos newest first beside the map, a page at a time, opening in the shared viewer.
/// Filters: when taken, account and favourites, applied by <see cref="RefreshCommand"/>.
/// </summary>
/// <param name="map">Reads the photo positions and photos.</param>
/// <param name="database">The photo index, for the accounts.</param>
/// <param name="tiles">Where the view caches the map tiles.</param>
/// <param name="marks">Stores the favourites and the photos never to be shown.</param>
/// <param name="thumbnails">Makes and keeps the thumbnails.</param>
/// <param name="folders">Opens the folder that holds a photo.</param>
/// <param name="localisation">The texts.</param>
/// <param name="culture">Formats numbers.</param>
/// <param name="images">Turns encoded image bytes into an image the view can draw.</param>
/// <param name="post">Runs an action on the UI thread.</param>
/// <param name="pageSize">How many photos one page of a cluster or box holds.</param>
internal sealed partial class MapViewModel(
    PhotoMap map,
    PhotoDatabase database,
    MapTiles tiles,
    PhotoMarkStore marks,
    ThumbnailCache thumbnails,
    IFolderOpener folders,
    LocalisationService localisation,
    CultureInfo culture,
    Func<Stream, IImage> images,
    Action<Action> post,
    int pageSize = MapViewModel.DefaultPageSize) : PhotoListViewModel(marks, thumbnails, folders, localisation, culture, images, post)
{
    /// <summary>How many photos one page holds unless told otherwise.</summary>
    public const int DefaultPageSize = 200;

    private IReadOnlyList<MapPoint> listed = [];
    private int loaded;
    private int generation;

    /// <summary>Where the view caches the map tiles.</summary>
    public MapTiles Tiles { get; } = tiles;

    /// <summary>"All accounts", then each account in the photo index by name.</summary>
    public ObservableCollection<AccountOption> Accounts { get; } = [];

    /// <summary>The account whose photos to show; <see cref="RefreshCommand"/> applies a change.</summary>
    [ObservableProperty]
    public partial AccountOption? SelectedAccount { get; set; }

    /// <summary>Whether only starred photos show; <see cref="RefreshCommand"/> applies a change.</summary>
    [ObservableProperty]
    public partial bool FavouritesOnly { get; set; }

    /// <summary>The first day taken to show; <see cref="RefreshCommand"/> applies a change.</summary>
    [ObservableProperty]
    public partial DateTime? TakenFrom { get; set; }

    /// <summary>The last day taken to show, whole; <see cref="RefreshCommand"/> applies a change.</summary>
    [ObservableProperty]
    public partial DateTime? TakenTo { get; set; }

    /// <summary>Every photo the filters let through that has a GPS position; the view clusters them with <see cref="Clusters"/> when it changes or zooms.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<MapPoint> Points { get; private set; } = [];

    /// <summary>How many photos the filters let through have no GPS position.</summary>
    [ObservableProperty]
    public partial string UnlocatedText { get; private set; } = string.Empty;

    /// <summary>How many photos the open cluster or box holds; empty when none is open.</summary>
    [ObservableProperty]
    public partial string SelectionText { get; private set; } = string.Empty;

    /// <summary>The photos of the open cluster or box loaded so far, newest first.</summary>
    public ObservableCollection<PhotoTile> Photos { get; } = [];

    /// <summary>Whether the open cluster or box holds photos beyond those loaded.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    public partial bool HasMore { get; private set; }

    /// <inheritdoc/>
    protected override IList<PhotoTile> ViewerPhotos => Photos;

    /// <inheritdoc/>
    protected override bool HasMorePhotos => HasMore;

    /// <inheritdoc/>
    protected override Task LoadMorePhotosAsync(CancellationToken cancellationToken) => LoadMoreAsync(cancellationToken);

    /// <summary>Groups <see cref="Points"/> into the clusters to draw.</summary>
    /// <param name="cellMetres">The side of a cluster's cell in Web Mercator metres; the view passes its metres per pixel times the marker spacing.</param>
    public IReadOnlyList<PhotoCluster> Clusters(double cellMetres) => MapClusters.Group(Points, cellMetres);

    /// <summary>Trims the tile cache and reads the accounts once, then the photo positions.</summary>
    [RelayCommand]
    private async Task StartAsync(CancellationToken cancellationToken)
    {
        if (Accounts.Count == 0)
        {
            _ = Task.Run(() => TileCache.Trim(Tiles.Folder, Tiles.CapacityBytes), CancellationToken.None);
            var read = await database.ReadAsync(
                async (context, token) => (await context.Photos.Select(photo => new { photo.AccountId, photo.AccountName }).Distinct().ToListAsync(token))
                    .ConvertAll(account => new AccountOption(account.AccountId, account.AccountName)),
                cancellationToken);
            if (read is not Ok<List<AccountOption>, string> { Value: var accounts })
            {
                Failed(Reason(read));
                return;
            }

            Accounts.Add(new AccountOption(null, Localisation.Get(PhotoManagerText.AllAccounts)));
            foreach (var account in accounts.OrderBy(account => account.Name, StringComparer.CurrentCultureIgnoreCase)) Accounts.Add(account);
            SelectedAccount = Accounts[0];
        }

        await RefreshAsync(cancellationToken);
    }

    /// <summary>Applies the filters: reads the photo positions and the count without one again, and closes the open cluster or box.</summary>
    [RelayCommand]
    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        var range = new TimelineRange(TakenFrom?.Date, TakenTo?.Date.AddDays(1));
        var filter = new TimelineFilter(SelectedAccount?.Id, FavouritesOnly);
        var points = await map.PointsAsync(range, filter, cancellationToken);
        var unlocated = await map.UnlocatedCountAsync(range, filter, cancellationToken);
        if (points is not Ok<IReadOnlyList<MapPoint>, string> { Value: var found } || unlocated is not Ok<int, string> { Value: var count })
        {
            Failed(Reason(points) + Reason(unlocated));
            return;
        }

        Show([]);
        Points = found;
        UnlocatedText = count == 0 ? Localisation.Get(PhotoManagerText.MapAllLocated)
            : Localisation.Format(count == 1 ? PhotoManagerText.MapUnlocatedOne : PhotoManagerText.MapUnlocated, ("count", count.ToString("N0", Culture)));
        MessageText = found.Count == 0 ? Localisation.Get(PhotoManagerText.MapEmpty) : string.Empty;
    }

    /// <summary>Lists a cluster's photos beside the map.</summary>
    /// <param name="cluster">The cluster clicked.</param>
    [RelayCommand]
    private Task OpenClusterAsync(PhotoCluster cluster, CancellationToken cancellationToken)
    {
        Show(cluster.Points);

        return LoadMoreAsync(cancellationToken);
    }

    /// <summary>Lists the photos in an area drawn on the map beside it.</summary>
    /// <param name="box">The area.</param>
    [RelayCommand]
    private Task SelectBoxAsync(MapBox box, CancellationToken cancellationToken)
    {
        Show([.. Points.Where(box.Holds)]);

        return LoadMoreAsync(cancellationToken);
    }

    /// <summary>Loads the next page of the open cluster or box.</summary>
    [RelayCommand]
    private async Task LoadMoreAsync(CancellationToken cancellationToken)
    {
        if (!HasMore) return;

        var current = generation;
        var ids = listed.Skip(loaded).Take(pageSize).Select(point => point.ItemId).ToList();
        loaded += ids.Count;
        HasMore = loaded < listed.Count;
        var read = await map.PhotosAsync(ids, cancellationToken);
        if (current != generation) return;

        _ = read.Tap(photos =>
        {
            foreach (var photo in photos) Photos.Add(new PhotoTile(photo.Photo, photo.Mark));
        }, Failed);
    }

    private void Show(IReadOnlyList<MapPoint> points)
    {
        generation++;
        Close();
        Photos.Clear();
        listed = [.. points.OrderByDescending(point => point.Taken ?? DateTime.MinValue).ThenBy(point => point.ItemId)];
        loaded = 0;
        HasMore = listed.Count > 0;
        SelectionText = listed.Count == 0 ? string.Empty
            : Localisation.Format(listed.Count == 1 ? PhotoManagerText.MapSelectionOne : PhotoManagerText.MapSelection, ("count", listed.Count.ToString("N0", Culture)));
    }

    private static string Reason<T>(Result<T, string> result) => result is Fail<T, string> failed ? failed.Error : string.Empty;

    private void Failed(string reason) => MessageText = Localisation.Format(PhotoManagerText.MapFailed, ("reason", reason));
}
