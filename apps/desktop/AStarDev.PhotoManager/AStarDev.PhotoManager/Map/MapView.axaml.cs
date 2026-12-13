using System.ComponentModel;
using AStarDev.PhotoManager.Photos;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using BruTile.Cache;
using BruTile.Predefined;
using BruTile.Web;
using Mapsui;
using Mapsui.Extensions;
using Mapsui.Layers;
using Mapsui.Styles;
using Mapsui.Tiling.Layers;

namespace AStarDev.PhotoManager.Map;

/// <summary>
/// The map: OpenStreetMap tiles, cached on disk, under the photo clusters, with the filters above and the photos of the open cluster or box beside it.
/// The clusters are worked out again whenever the map zooms. A click on a cluster lists its photos; Shift and a drag lists the photos in the box drawn.
/// Only the tiles of the area in view are requested from OpenStreetMap; no photo data leaves the machine.
/// </summary>
public partial class MapView : UserControl
{
    // A cluster takes a cell this many pixels wide, so markers rarely overlap.
    private const double CellPixels = 64;

    private const string UserAgent = "AStarDev.PhotoManager/1.0";

    // OpenStreetMap has no dark tiles, so under a dark theme the tiles are dimmed over a dark background.
    private const double DarkTileOpacity = 0.7;

    private readonly MemoryLayer clusters = new("Photos") { Style = null };
    private TileLayer? tileLayer;
    private MapViewModel? watched;
    private double clusteredAt = double.NaN;
    private Point? boxStart;

    /// <summary>Loads the view declared in <c>MapView.axaml</c> and follows the map, the grid and the pointer.</summary>
    public MapView()
    {
        InitializeComponent();
        Grid.ElementPrepared += (_, e) =>
        {
            if (ViewModel is { } map && e.Element.DataContext is PhotoTile tile) _ = map.ShowThumbnailAsync(tile);
        };
        Grid.ElementClearing += (_, e) =>
        {
            if (e.Element.DataContext is PhotoTile tile) PhotoListViewModel.HideThumbnail(tile);
        };
        Scroller.ScrollChanged += (_, _) => LoadMoreNearTheEnd();
        MapHost.AddHandler(PointerPressedEvent, OnBoxPressed, RoutingStrategies.Tunnel);
        MapHost.AddHandler(PointerMovedEvent, OnBoxMoved, RoutingStrategies.Tunnel);
        MapHost.AddHandler(PointerReleasedEvent, OnBoxReleased, RoutingStrategies.Tunnel);
        ActualThemeVariantChanged += (_, _) => Shade();
    }

    private MapViewModel? ViewModel => DataContext as MapViewModel;

    /// <inheritdoc/>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (watched is not null) watched.PropertyChanged -= OnViewModelChanged;

        watched = ViewModel;
        if (watched is null) return;

        MapControl.Map = NewMap(watched.Tiles);
        Shade();
        watched.PropertyChanged += OnViewModelChanged;
        watched.StartCommand.Execute(null);
    }

    private Mapsui.Map NewMap(MapTiles tiles)
    {
        var map = new Mapsui.Map();
        var source = new HttpTileSource(new GlobalSphericalMercator(), "https://tile.openstreetmap.org/{z}/{x}/{y}.png", name: "OpenStreetMap",
            persistentCache: new FileCache(tiles.Folder, "png", TimeSpan.FromDays(30)), attribution: new BruTile.Attribution("© OpenStreetMap contributors", "https://www.openstreetmap.org/copyright"),
            configureHttpRequestMessage: request => request.Headers.TryAddWithoutValidation("User-Agent", UserAgent));
        tileLayer = new TileLayer(source) { Name = "OpenStreetMap" };
        map.Layers.Add(tileLayer);
        map.Layers.Add(clusters);
        map.Navigator.ViewportChanged += (_, _) => Recluster(force: false);
        map.Tapped += (_, e) =>
        {
            if (e.GetMapInfo([clusters]).Feature?.Data is PhotoCluster cluster) ViewModel?.OpenClusterCommand.Execute(cluster);
        };

        return map;
    }

    private void Shade()
    {
        if (tileLayer is null) return;

        var dark = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
        tileLayer.Opacity = dark ? DarkTileOpacity : 1;
        MapControl.Map.BackColor = dark ? Color.FromArgb(255, 30, 31, 34) : Color.White;
        MapControl.Map.RefreshGraphics();
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MapViewModel.Points)) return;

        Recluster(force: true);
        if (ViewModel is { Points.Count: > 0 } map) MapControl.Map.Navigator.ZoomToBox(Extent(map.Points), MBoxFit.Fit);
    }

    private void Recluster(bool force)
    {
        var resolution = MapControl.Map.Navigator.Viewport.Resolution;
        if (ViewModel is not { } map || resolution <= 0 || (!force && resolution.Equals(clusteredAt))) return;

        clusteredAt = resolution;
        clusters.Features = [.. map.Clusters(resolution * CellPixels).Select(Marker)];
        clusters.DataHasChanged();
    }

    private static PointFeature Marker(PhotoCluster cluster)
    {
        var size = Math.Min(1.6, 0.6 + (Math.Log10(cluster.Points.Count) * 0.3));
        var marker = new PointFeature(cluster.X, cluster.Y) { Data = cluster };
        marker.Styles.Add(new SymbolStyle { SymbolType = SymbolType.Ellipse, SymbolScale = size, Fill = new Brush(Color.FromArgb(220, 0, 120, 215)), Outline = new Pen(Color.White, 2) });
        marker.Styles.Add(new LabelStyle { Text = cluster.Points.Count.ToString(System.Globalization.CultureInfo.CurrentCulture), ForeColor = Color.White, BackColor = null, Font = new Font { Size = 12, Bold = true } });

        return marker;
    }

    private static MRect Extent(IReadOnlyList<MapPoint> points)
    {
        var projected = points.Select(point => MapClusters.ToMercator(point.Latitude, point.Longitude)).ToList();
        var rect = new MRect(projected.Min(p => p.X), projected.Min(p => p.Y), projected.Max(p => p.X), projected.Max(p => p.Y));

        // A single place gets some surroundings rather than the closest zoom.
        return rect.Width < 2_000 && rect.Height < 2_000 ? rect.Grow(5_000) : rect.Grow(rect.Width * 0.05, rect.Height * 0.05);
    }

    private void OnBoxPressed(object? sender, PointerPressedEventArgs e)
    {
        if ((e.KeyModifiers & KeyModifiers.Shift) == 0 || !e.GetCurrentPoint(MapHost).Properties.IsLeftButtonPressed) return;

        boxStart = e.GetPosition(MapHost);
        DrawBox(boxStart.Value, boxStart.Value);
        Box.IsVisible = true;
        e.Pointer.Capture(MapHost);
        e.Handled = true;
    }

    private void OnBoxMoved(object? sender, PointerEventArgs e)
    {
        if (boxStart is not { } start) return;

        DrawBox(start, e.GetPosition(MapHost));
        e.Handled = true;
    }

    private void OnBoxReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (boxStart is not { } start) return;

        var end = e.GetPosition(MapHost);
        (boxStart, Box.IsVisible) = (null, false);
        e.Pointer.Capture(null);
        e.Handled = true;
        var viewport = MapControl.Map.Navigator.Viewport;
        var (first, second) = (viewport.ScreenToWorld(start.X, start.Y), viewport.ScreenToWorld(end.X, end.Y));
        var (south, west) = MapClusters.FromMercator(Math.Min(first.X, second.X), Math.Min(first.Y, second.Y));
        var (north, east) = MapClusters.FromMercator(Math.Max(first.X, second.X), Math.Max(first.Y, second.Y));
        ViewModel?.SelectBoxCommand.Execute(new MapBox(south, west, north, east));
    }

    private void DrawBox(Point start, Point end)
    {
        Canvas.SetLeft(Box, Math.Min(start.X, end.X));
        Canvas.SetTop(Box, Math.Min(start.Y, end.Y));
        (Box.Width, Box.Height) = (Math.Abs(end.X - start.X), Math.Abs(end.Y - start.Y));
    }

    private void LoadMoreNearTheEnd()
    {
        if (ViewModel is { HasMore: true } map && Scroller.Offset.Y + (2 * Scroller.Viewport.Height) >= Scroller.Extent.Height) map.LoadMoreCommand.Execute(null);
    }
}
