namespace AStarDev.PhotoAndFileManager.Events;

/// <summary>A place on the map.</summary>
/// <param name="Latitude">Degrees north.</param>
/// <param name="Longitude">Degrees east.</param>
internal sealed record GeoPoint(double Latitude, double Longitude);

/// <summary>What trip detection needs to know about an event.</summary>
/// <param name="Id">The event.</param>
/// <param name="Start">When its first photo was taken.</param>
/// <param name="End">When its last photo was taken.</param>
/// <param name="Centre">The middle of its photos' locations; none when none records one.</param>
/// <param name="TripId">The trip it was in after the previous run; none when it was in none.</param>
internal sealed record TripEvent(long Id, DateTime Start, DateTime End, GeoPoint? Centre, long? TripId);

/// <summary>Finds trips: runs of events away from home. Pure: no I/O.</summary>
internal static class TripDetection
{
    /// <summary>The configuration key for how far from home a trip must go, in kilometres.</summary>
    public const string AwayKilometresKey = "Trips:AwayKilometres";

    /// <summary>A trip goes more than 100 km from home unless configured otherwise.</summary>
    public const double DefaultAwayKilometres = 100;

    // A location cell is about 10 km across, so photos around one home share a cell.
    private const double CellDegrees = 0.1;

    /// <summary>
    /// A trip is a run of consecutive events further than <paramref name="awayKilometres"/> from home, over at least one night, with no event at home between them.
    /// An event without a location neither breaks a run nor starts one.
    /// </summary>
    /// <returns>Each trip's events, oldest first; none without a home.</returns>
    public static IReadOnlyList<IReadOnlyList<TripEvent>> Find(IEnumerable<TripEvent> events, GeoPoint? home, double awayKilometres)
    {
        if (home is null) return [];

        var trips = new List<IReadOnlyList<TripEvent>>();
        var run = new List<TripEvent>();
        var unplaced = new List<TripEvent>();
        foreach (var photoEvent in events.OrderBy(photoEvent => photoEvent.Start))
        {
            if (photoEvent.Centre is not { } centre)
            {
                if (run.Count > 0) unplaced.Add(photoEvent);
                continue;
            }

            if (EventGrouping.Kilometres(home.Latitude, home.Longitude, centre.Latitude, centre.Longitude) > awayKilometres)
            {
                run.AddRange(unplaced);
                unplaced.Clear();
                run.Add(photoEvent);
                continue;
            }

            Close(run, trips);
            unplaced.Clear();
        }

        Close(run, trips);

        return trips;
    }

    /// <summary>Proposes home as the place photos were taken on the most days: the centre of the busiest ten-kilometre cell.</summary>
    /// <returns>The proposed home; none when no photo records a location.</returns>
    public static GeoPoint? ProposeHome(IEnumerable<(DateTime Taken, double Latitude, double Longitude)> photos)
        => photos.GroupBy(photo => (Math.Floor(photo.Latitude / CellDegrees), Math.Floor(photo.Longitude / CellDegrees)))
            .Select(cell => (Days: cell.Select(photo => photo.Taken.Date).Distinct().Count(), Count: cell.Count(), Cell: cell))
            .OrderByDescending(cell => cell.Days).ThenByDescending(cell => cell.Count).ThenBy(cell => cell.Cell.Key)
            .Select(cell => new GeoPoint(cell.Cell.Average(photo => photo.Latitude), cell.Cell.Average(photo => photo.Longitude)))
            .FirstOrDefault();

    private static void Close(List<TripEvent> run, List<IReadOnlyList<TripEvent>> trips)
    {
        if (run.Count > 0 && run[^1].End.Date > run[0].Start.Date) trips.Add([.. run]);
        run.Clear();
    }
}

/// <summary>How far from home a trip must go.</summary>
/// <param name="AwayKilometres">A trip's events are all further than this from home.</param>
internal sealed record TripRules(double AwayKilometres)
{
    /// <summary>100 km.</summary>
    public static readonly TripRules Default = new(TripDetection.DefaultAwayKilometres);
}
