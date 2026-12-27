using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Events;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Events;

public sealed class EventFinderShould : IDisposable
{
    private static readonly DateTime Noon = new(2024, 7, 14, 12, 0, 0);

    private readonly TemporaryPhotoDatabase temporary = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task group_dated_photos_and_count_those_left_out_with_only_a_fallback_date()
    {
        var first = await SeedAsync(0, latitude: 51.5, longitude: -0.12);
        var second = await SeedAsync(1, latitude: 51.52, longitude: -0.10);
        var later = await SeedAsync(30);
        var fallback = await SeedAsync(2, estimated: true);

        var run = await RunAsync();

        run.ShouldBe(new EventRun(2, 3, 1));
        var events = await EventsAsync();
        events.Select(photoEvent => (photoEvent.Start, photoEvent.End, photoEvent.PhotoCount)).ShouldBe([(Noon, Noon.AddHours(1), 2), (Noon.AddHours(30), Noon.AddHours(30), 1)]);
        events[0].Latitude!.Value.ShouldBe(51.51, 1e-9);
        events[0].Longitude!.Value.ShouldBe(-0.11, 1e-9);
        events[0].CoverItemId.ShouldBe(second.ItemId);
        var photos = (await temporary.PhotosAsync()).ToDictionary(photo => photo.ItemId);
        (photos[first.ItemId].EventId, photos[second.ItemId].EventId, photos[later.ItemId].EventId, photos[fallback.ItemId].EventId)
            .ShouldBe((events[0].Id, events[0].Id, events[1].Id, null));
    }

    [Fact]
    public async Task count_copies_of_one_photo_once()
    {
        _ = await SeedAsync(0, hash: "same");
        _ = await SeedAsync(0, hash: "same");
        _ = await SeedAsync(1);

        _ = await RunAsync();

        (await EventsAsync()).ShouldHaveSingleItem().ShouldSatisfyAllConditions(photoEvent => photoEvent.PhotoCount.ShouldBe(2), photoEvent => photoEvent.Members.ShouldBe(3));
    }

    [Fact]
    public async Task let_new_photos_join_an_event_and_keep_its_id_and_name()
    {
        _ = await SeedAsync(0);
        _ = await SeedAsync(1);
        _ = await RunAsync();
        var named = (await EventsAsync()).Single();
        await RenameAsync(named.Id, "Ada's birthday");

        var joining = await SeedAsync(2.5);
        var apart = await SeedAsync(48);
        var run = await RunAsync();

        run.ShouldBe(new EventRun(2, 4, 0));
        var events = await EventsAsync();
        (events[0].Id, events[0].Name, events[0].End, events[0].PhotoCount).ShouldBe((named.Id, "Ada's birthday", Noon.AddHours(2.5), 3));
        var photos = (await temporary.PhotosAsync()).ToDictionary(photo => photo.ItemId);
        (photos[joining.ItemId].EventId, photos[apart.ItemId].EventId).ShouldBe((named.Id, events[1].Id));
    }

    [Fact]
    public async Task do_nothing_until_a_photo_is_new_or_removed()
    {
        _ = await SeedAsync(0);
        var leaving = await SeedAsync(10);
        _ = await RunAsync();

        var unchanged = await new EventFinder(temporary.Database, EventRules.Default, TripRules.Default, Idle(), TimeProvider.System, NullLogger<EventFinder>.Instance).RunAsync(Token);
        await using (var context = temporary.Database.CreateContext())
        {
            _ = await context.Photos.Where(photo => photo.ItemId == leaving.ItemId).ExecuteDeleteAsync(Token);
        }

        var afterRemoval = await RunAsync();

        unchanged.ShouldBe(Result.Success<Option<EventRun>, string>(Option.None<EventRun>()));
        afterRemoval.ShouldBe(new EventRun(1, 1, 0));
        (await EventsAsync()).ShouldHaveSingleItem().Start.ShouldBe(Noon);
    }

    [Fact]
    public async Task find_a_trip_away_from_the_home_set_name_it_after_its_places_and_keep_its_name()
    {
        _ = await temporary.MigratedAsync();
        _ = await new HomeSettings(temporary.Database).SaveAsync(new GeoPoint(51.5, -0.12), Token);
        _ = await SeedAsync(-72, latitude: 51.5, longitude: -0.12);
        _ = await SeedAsync(0, latitude: 36.72, longitude: -4.42, town: "Málaga", country: "Spain");
        _ = await SeedAsync(26, latitude: 36.75, longitude: -3.87, town: "Nerja", country: "Spain");
        _ = await SeedAsync(27, latitude: 36.72, longitude: -4.42, town: "Málaga", country: "Spain");

        var run = await RunAsync();
        await using (var context = temporary.Database.CreateContext())
        {
            _ = await context.Trips.ExecuteUpdateAsync(setters => setters.SetProperty(trip => trip.Name, "Spain with Ada"), Token);
        }

        _ = await SeedAsync(28, latitude: 36.72, longitude: -4.42, town: "Málaga", country: "Spain");
        var again = await RunAsync();

        (run.Trips, again.Trips).ShouldBe((1, 1));
        await using var read = temporary.Database.CreateContext();
        var trip = await read.Trips.AsNoTracking().SingleAsync(Token);
        (trip.Places, trip.Name, trip.Start, trip.End, trip.EventCount, trip.PhotoCount).ShouldBe(("Málaga, Spain", "Spain with Ada", Noon, Noon.AddHours(28), 2, 4));
        (await read.Events.CountAsync(photoEvent => photoEvent.TripId == trip.Id, Token)).ShouldBe(2);
    }

    [Fact]
    public async Task work_the_trips_out_again_when_home_changes()
    {
        _ = await SeedAsync(0, latitude: 36.72, longitude: -4.42);
        _ = await SeedAsync(26, latitude: 36.72, longitude: -4.42);
        var proposed = await RunAsync();

        _ = await new HomeSettings(temporary.Database).SaveAsync(new GeoPoint(51.5, -0.12), Token);
        var moved = await RunAsync();

        (proposed.Trips, moved.Trips).ShouldBe((0, 1));
    }

    public void Dispose() => temporary.Dispose();

    private PhotoStageWorker Idle() => new PerceptualHashWorker(temporary.Database, 1, TimeProvider.System, NullLogger<PerceptualHashWorker>.Instance);

    private async Task<EventRun> RunAsync()
        => (await new EventFinder(temporary.Database, EventRules.Default, TripRules.Default, Idle(), TimeProvider.System, NullLogger<EventFinder>.Instance).RunAsync(Token))
            .ShouldBeOfType<Ok<Option<EventRun>, string>>().Value.ShouldBeOfType<Option<EventRun>.Some>().Value;

    private async Task<List<PhotoEvent>> EventsAsync()
    {
        await using var context = temporary.Database.CreateContext();

        return await context.Events.AsNoTracking().OrderBy(photoEvent => photoEvent.Start).ToListAsync(Token);
    }

    private async Task RenameAsync(long id, string name)
    {
        await using var context = temporary.Database.CreateContext();
        _ = await context.Events.Where(photoEvent => photoEvent.Id == id).ExecuteUpdateAsync(setters => setters.SetProperty(photoEvent => photoEvent.Name, name), Token);
    }

    private async Task<Photo> SeedAsync(
        double hours, double? latitude = null, double? longitude = null, bool estimated = false, string? hash = null, string? town = null, string? country = null)
    {
        var database = await temporary.MigratedAsync();
        var photo = new Photo
        {
            ItemId = Guid.NewGuid(), RelativePath = $"{Guid.NewGuid():N}.jpg", LocalHash = hash ?? Guid.NewGuid().ToString(), DateTaken = Noon.AddHours(hours), DateTakenEstimated = estimated,
            Latitude = latitude, Longitude = longitude, Town = town, Country = country, MetadataState = ProcessingState.Done
        };
        await using var context = database.CreateContext();
        _ = context.Photos.Add(photo);
        _ = await context.SaveChangesAsync(Token);

        return photo;
    }
}
