namespace AStarDev.PhotoAndFileManager.Map;

/// <summary>Photos shown on the map as one marker with their count.</summary>
/// <param name="X">The marker's position east, in Web Mercator metres: the mean of its photos'.</param>
/// <param name="Y">The marker's position north, in Web Mercator metres.</param>
/// <param name="Points">Its photos.</param>
internal sealed record PhotoCluster(double X, double Y, IReadOnlyList<MapPoint> Points);

/// <summary>Groups photo positions into clusters on a square grid in Web Mercator metres, the map's own projection, so the cells look the same size at any latitude.</summary>
internal static class MapClusters
{
    private const double EarthRadius = 6_378_137;

    // The grid starts at the map's south-west corner, so a cell as big as the world holds every point.
    private const double HalfWorld = EarthRadius * Math.PI;

    /// <summary>Groups the points by grid cell; smaller cells, as when zooming in, split clusters.</summary>
    /// <param name="points">The photo positions.</param>
    /// <param name="cellMetres">The side of a cell in Web Mercator metres, such as the map's metres per pixel times the marker spacing.</param>
    /// <returns>
    /// One cluster per occupied cell.
    /// shortcut: points either side of a cell edge stay apart however close; merge neighbouring cells if markers crowd.
    /// </returns>
    public static IReadOnlyList<PhotoCluster> Group(IEnumerable<MapPoint> points, double cellMetres)
        => [.. points.Select(point => (Point: point, Position: ToMercator(point.Latitude, point.Longitude)))
            .GroupBy(placed => (Math.Floor((placed.Position.X + HalfWorld) / cellMetres), Math.Floor((placed.Position.Y + HalfWorld) / cellMetres)))
            .Select(cell => new PhotoCluster(cell.Average(placed => placed.Position.X), cell.Average(placed => placed.Position.Y), [.. cell.Select(placed => placed.Point)]))];

    /// <summary>Projects a GPS position to Web Mercator (EPSG:3857), the projection of OpenStreetMap's tiles.</summary>
    /// <param name="latitude">The latitude in degrees; clamped to ±85.0511, the edge of the map.</param>
    /// <param name="longitude">The longitude in degrees.</param>
    /// <returns>Metres east and north of where the equator meets the prime meridian.</returns>
    public static (double X, double Y) ToMercator(double latitude, double longitude)
    {
        var clamped = Math.Clamp(latitude, -85.0511, 85.0511) * Math.PI / 180;

        return (EarthRadius * longitude * Math.PI / 180, EarthRadius * Math.Log(Math.Tan((Math.PI / 4) + (clamped / 2))));
    }

    /// <summary>Projects Web Mercator metres back to a GPS position.</summary>
    /// <param name="x">Metres east.</param>
    /// <param name="y">Metres north.</param>
    /// <returns>The latitude and longitude in degrees.</returns>
    public static (double Latitude, double Longitude) FromMercator(double x, double y)
        => (((2 * Math.Atan(Math.Exp(y / EarthRadius))) - (Math.PI / 2)) * 180 / Math.PI, x / EarthRadius * 180 / Math.PI);
}
