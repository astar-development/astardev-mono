namespace AStarDev.PhotoAndFileManager.Events;

/// <summary>When one event ends and the next begins.</summary>
/// <param name="Gap">A longer gap between two photos starts a new event.</param>
/// <param name="JumpKilometres">A photo further than this from the event's last photo with a location starts a new event, however short the gap.</param>
internal sealed record EventRules(TimeSpan Gap, double JumpKilometres)
{
    /// <summary>The configuration key for the gap in hours.</summary>
    public const string GapHoursKey = "Events:GapHours";

    /// <summary>The configuration key for the jump in kilometres.</summary>
    public const string JumpKilometresKey = "Events:JumpKilometres";

    /// <summary>Three hours, or 50 km.</summary>
    public static readonly EventRules Default = new(TimeSpan.FromHours(3), 50);
}

/// <summary>What event grouping needs to know about a photo.</summary>
/// <param name="ItemId">The photo.</param>
/// <param name="Taken">When it was taken, on the timeline.</param>
/// <param name="Latitude">Where, when it records a location.</param>
/// <param name="Longitude">Where, when it records a location.</param>
/// <param name="Copy">What makes two copies of one photo the same, such as its content hash; copies count once.</param>
/// <param name="EventId">The event it was in after the previous run; none for a new photo.</param>
internal sealed record EventPhoto(Guid ItemId, DateTime Taken, double? Latitude, double? Longitude, string Copy, long? EventId);

/// <summary>Splits photos into events by time and place. Pure: no I/O.</summary>
internal static class EventGrouping
{
    private const double EarthRadiusKilometres = 6_371;

    /// <summary>Sorts the photos by when they were taken and starts a new event after a long gap, or a jump in location when both photos record one.</summary>
    /// <returns>The events, oldest first, each with its photos in order.</returns>
    public static IReadOnlyList<IReadOnlyList<EventPhoto>> Group(IEnumerable<EventPhoto> photos, EventRules rules)
    {
        var events = new List<IReadOnlyList<EventPhoto>>();
        List<EventPhoto>? current = null;
        EventPhoto? previous = null;
        EventPhoto? located = null;
        foreach (var photo in photos.OrderBy(photo => photo.Taken).ThenBy(photo => photo.ItemId))
        {
            var jumped = photo is { Latitude: { } latitude, Longitude: { } longitude } && located is { Latitude: { } lastLatitude, Longitude: { } lastLongitude }
                && Kilometres(lastLatitude, lastLongitude, latitude, longitude) > rules.JumpKilometres;
            if (current is null || photo.Taken - previous!.Taken > rules.Gap || jumped)
            {
                current = [];
                events.Add(current);
                located = null;
            }

            current.Add(photo);
            previous = photo;
            if (photo.Latitude is not null && photo.Longitude is not null) located = photo;
        }

        return events;
    }

    /// <summary>The great-circle distance between two points.</summary>
    /// <returns>Kilometres.</returns>
    public static double Kilometres(double latitude1, double longitude1, double latitude2, double longitude2)
    {
        static double Radians(double degrees) => degrees * Math.PI / 180;

        var (dLatitude, dLongitude) = (Radians(latitude2 - latitude1), Radians(longitude2 - longitude1));
        var a = (Math.Sin(dLatitude / 2) * Math.Sin(dLatitude / 2)) + (Math.Cos(Radians(latitude1)) * Math.Cos(Radians(latitude2)) * Math.Sin(dLongitude / 2) * Math.Sin(dLongitude / 2));

        return 2 * EarthRadiusKilometres * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }
}
