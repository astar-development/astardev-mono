using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoAndFileManager.Events;

/// <summary>Where home is, for trips: set by the user in settings, kept in the photo index's settings; otherwise proposed from the library.</summary>
/// <param name="database">The photo index.</param>
internal sealed class HomeSettings(PhotoDatabase database)
{
    /// <summary>The setting's key; its value is <c>latitude,longitude</c> in invariant culture.</summary>
    public const string Key = "Trips:Home";

    /// <summary>Reads the home the user set.</summary>
    /// <returns>Home; none when the user has not set one.</returns>
    public async Task<Option<GeoPoint>> HomeAsync(CancellationToken cancellationToken)
        => (await database.ReadAsync((context, token) => Read(context, token), cancellationToken)).Match(home => home, _ => Option.None<GeoPoint>());

    /// <summary>Proposes home as the place photos were taken on the most days (<see cref="TripDetection.ProposeHome"/>).</summary>
    /// <returns>The proposed home; none when no photo records a location or the index cannot be read.</returns>
    public async Task<Option<GeoPoint>> ProposeAsync(CancellationToken cancellationToken)
        => (await database.ReadAsync((context, token) => Propose(context, token), cancellationToken)).Match(home => home, _ => Option.None<GeoPoint>());

    /// <summary>Sets home, or with none clears it so it is proposed from the library; trips are worked out again.</summary>
    /// <returns><see cref="Unit"/>; or why it could not be saved.</returns>
    public Task<Result<Unit, string>> SaveAsync(GeoPoint? home, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            var setting = await context.Settings.FirstOrDefaultAsync(row => row.Key == Key, token);
            if (home is null)
            {
                if (setting is not null) _ = context.Settings.Remove(setting);
            }
            else
            {
                setting ??= context.Settings.Add(new PhotoIndexSetting { Key = Key }).Entity;
                setting.Value = string.Create(CultureInfo.InvariantCulture, $"{home.Latitude},{home.Longitude}");
            }

            _ = await context.SaveChangesAsync(token);

            return Unit.Instance;
        }, cancellationToken);

    /// <summary>The home trips use: the one the user set, else the proposed one.</summary>
    /// <returns>Home; none when neither is known.</returns>
    internal static async Task<GeoPoint?> InUseAsync(PhotoIndexDbContext context, CancellationToken cancellationToken)
        => (await Read(context, cancellationToken)).Match(home => home, () => (GeoPoint?)null) ?? (await Propose(context, cancellationToken)).Match(home => home, () => (GeoPoint?)null);

    private static async Task<Option<GeoPoint>> Read(PhotoIndexDbContext context, CancellationToken cancellationToken)
    {
        var saved = await context.Settings.AsNoTracking().Where(setting => setting.Key == Key).Select(setting => setting.Value).FirstOrDefaultAsync(cancellationToken);
        var parts = saved?.Split(',');

        return parts is [var latitude, var longitude]
            && double.TryParse(latitude, NumberStyles.Float, CultureInfo.InvariantCulture, out var north)
            && double.TryParse(longitude, NumberStyles.Float, CultureInfo.InvariantCulture, out var east)
                ? Option.Some(new GeoPoint(north, east))
                : Option.None<GeoPoint>();
    }

    private static async Task<Option<GeoPoint>> Propose(PhotoIndexDbContext context, CancellationToken cancellationToken)
    {
        var located = await context.Photos.AsNoTracking().Where(photo => photo.TimelineDate != null && photo.Latitude != null && photo.Longitude != null)
            .Select(photo => new { photo.TimelineDate, photo.Latitude, photo.Longitude }).ToListAsync(cancellationToken);

        return TripDetection.ProposeHome(located.Select(photo => (photo.TimelineDate!.Value, photo.Latitude!.Value, photo.Longitude!.Value))) is { } home
            ? Option.Some(home)
            : Option.None<GeoPoint>();
    }
}
