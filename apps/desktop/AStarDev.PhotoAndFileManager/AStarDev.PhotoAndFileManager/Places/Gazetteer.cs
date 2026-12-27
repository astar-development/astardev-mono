using System.Globalization;
using System.IO.Compression;
using AStarDev.FunctionalParadigm;

namespace AStarDev.PhotoAndFileManager.Places;

/// <summary>Where a GPS position is: its town, the town's region and country, in English.</summary>
/// <param name="Town">The town, such as <c>Málaga</c>.</param>
/// <param name="Region">The town's region (GeoNames' first-level division), such as <c>Andalusia</c>; empty when GeoNames names none.</param>
/// <param name="Country">The country, such as <c>Spain</c>.</param>
internal sealed record GeoPlace(string Town, string Region, string Country);

/// <summary>
/// Names the town a GPS position is in, offline, from GeoNames' towns of 5,000 people or more (CC BY 4.0, see <c>Places/GeoNames/NOTICE.md</c>) embedded in the app.
/// The towns are read on first use and kept in one-degree cells, so a lookup only measures the towns in the nine cells around the position.
/// The distances are flat-earth approximations, close enough over the 100 km or so a lookup spans.
/// </summary>
internal sealed class Gazetteer
{
    /// <summary>How far from a town's centre a photo still counts as taken in it, in kilometres.</summary>
    public const double TownKilometres = 10;

    private const string Folder = "Places/GeoNames/";

    private const double KilometresPerDegree = 111.2;

    private readonly Lazy<Dictionary<(int Latitude, int Longitude), List<Town>>> cells = new(Load);

    /// <summary>The town a photo at the position was taken in and its country, such as <c>Paris, France</c>; see <see cref="Locate"/>.</summary>
    /// <param name="latitude">The latitude in degrees.</param>
    /// <param name="longitude">The longitude in degrees.</param>
    /// <returns>The town and country; none where <see cref="Locate"/> finds none.</returns>
    public Option<string> Nearest(double latitude, double longitude) => Locate(latitude, longitude).Map(place => $"{place.Town}, {place.Country}");

    /// <summary>
    /// The town a photo at the position was taken in, with its region and country: the largest town within <see cref="TownKilometres"/>,
    /// so a district or suburb gives way to its city, else the nearest town.
    /// </summary>
    /// <param name="latitude">The latitude in degrees.</param>
    /// <param name="longitude">The longitude in degrees.</param>
    /// <returns>
    /// The place; none when no town lies in the one-degree cells around the position, such as at sea.
    /// shortcut: so the reach is one to two degrees (roughly 100 to 200 km, less east and west near the poles); search further out if remote photos need a name.
    /// </returns>
    public Option<GeoPlace> Locate(double latitude, double longitude)
    {
        var (row, column) = Cell(latitude, longitude);
        var squash = Math.Cos(latitude * Math.PI / 180);
        var towns = Enumerable.Range(row - 1, 3)
            .SelectMany(cellRow => Enumerable.Range(column - 1, 3).Select(cellColumn => (cellRow, Wrap(cellColumn))))
            .SelectMany(cell => cells.Value.GetValueOrDefault(cell) ?? [])
            .Select(town => (Town: town, Kilometres: KilometresPerDegree * Math.Sqrt(Squared(town.Latitude - latitude, squash * (((town.Longitude - longitude + 540) % 360) - 180)))))
            .ToList();
        var town = towns.Where(near => near.Kilometres <= TownKilometres).Select(near => near.Town).MaxBy(near => near.Population)
                   ?? towns.OrderBy(near => near.Kilometres).Select(near => near.Town).FirstOrDefault();

        return town is null ? Option.None<GeoPlace>() : Option.Some(town.Place);
    }

    private static double Squared(double north, double east) => (north * north) + (east * east);

    private static (int Row, int Column) Cell(double latitude, double longitude) => ((int)Math.Floor(latitude), Wrap((int)Math.Floor(longitude)));

    // Columns run from -180 to 179, so the cells either side of the antimeridian are neighbours.
    private static int Wrap(int column) => ((((column + 180) % 360) + 360) % 360) - 180;

    private static Dictionary<(int, int), List<Town>> Load()
    {
        var countries = Names("countries.tsv");
        var regions = Names("regions.tsv");
        var cells = new Dictionary<(int, int), List<Town>>();
        foreach (var fields in Lines("cities.tsv.gz", gzipped: true).Select(line => line.Split('\t')))
        {
            var place = new GeoPlace(fields[0], regions.GetValueOrDefault($"{fields[1]}.{fields[5]}", string.Empty), countries.GetValueOrDefault(fields[1], fields[1]));
            var town = new Town(place, double.Parse(fields[2], CultureInfo.InvariantCulture), double.Parse(fields[3], CultureInfo.InvariantCulture),
                long.Parse(fields[4], CultureInfo.InvariantCulture));
            var cell = Cell(town.Latitude, town.Longitude);
            if (!cells.TryGetValue(cell, out var towns)) cells[cell] = towns = [];
            towns.Add(town);
        }

        return cells;
    }

    private static Dictionary<string, string> Names(string name) => Lines(name, gzipped: false).Select(line => line.Split('\t')).ToDictionary(fields => fields[0], fields => fields[1]);

    // The files are embedded at build time, so a missing one is a build mistake, caught by the tests, not a runtime failure.
    private static IEnumerable<string> Lines(string name, bool gzipped)
    {
        using var resource = typeof(Gazetteer).Assembly.GetManifestResourceStream(Folder + name)!;
        using var stream = gzipped ? new GZipStream(resource, CompressionMode.Decompress) : resource;
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length > 0) yield return line;
        }
    }

    private sealed record Town(GeoPlace Place, double Latitude, double Longitude, long Population);
}
