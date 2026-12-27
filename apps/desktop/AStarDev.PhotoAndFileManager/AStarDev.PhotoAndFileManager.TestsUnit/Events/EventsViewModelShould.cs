using System.Globalization;
using AStarDev.PhotoAndFileManager.Events;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Photos;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Avalonia;
using Avalonia.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Events;

public sealed class EventsViewModelShould : IDisposable
{
    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);
    private static readonly DateTime Noon = new(2024, 7, 14, 12, 0, 0);
    private static readonly Guid Ada = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid Bob = Guid.Parse("00000000-0000-0000-0000-00000000000b");

    private readonly TemporaryPhotoDatabase temporary = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task list_trips_and_events_newest_first_with_dates_places_and_counts()
    {
        _ = await SeedAsync(0, town: "London", country: "United Kingdom");
        _ = await SeedAsync(1, town: "London", country: "United Kingdom");
        _ = await SeedAsync(24 * 400);

        var events = await EventsAsync();

        events.Moments.Select(moment => (moment.Title, moment.Dates, moment.Details)).ShouldBe([
            ("Monday, 18 August 2025", "Monday, 18 August 2025", "1 photos"),
            ("London, United Kingdom, Sunday, 14 July 2024", "Sunday, 14 July 2024", "2 photos")
        ]);
        events.Years.Select(year => year.Name).ShouldBe(["All years", "2025", "2024"]);
    }

    [Fact]
    public async Task filter_by_year_account_and_trips_only()
    {
        _ = await SeedAsync(0, account: Bob);
        _ = await SeedAsync(24 * 400);
        var events = await EventsAsync();

        events.SelectedYear = events.Years.Single(year => year.Year == 2024);
        await events.RefreshCommand.ExecuteAsync(null);
        var byYear = events.Moments.Select(moment => moment.Dates).ToList();
        events.SelectedYear = events.Years[0];
        events.SelectedAccount = events.Accounts.Single(account => account.Id == Ada);
        await events.RefreshCommand.ExecuteAsync(null);
        var byAccount = events.Moments.Select(moment => moment.Dates).ToList();
        events.TripsOnly = true;
        await events.RefreshCommand.ExecuteAsync(null);

        byYear.ShouldBe(["Sunday, 14 July 2024"]);
        byAccount.ShouldBe(["Monday, 18 August 2025"]);
        events.Moments.ShouldBeEmpty();
    }

    [Fact]
    public async Task open_an_event_and_rename_it_keeping_the_name_through_a_rerun()
    {
        _ = await SeedAsync(0);
        _ = await SeedAsync(1);
        var events = await EventsAsync();

        await events.OpenCommand.ExecuteAsync(events.Moments[0]);
        var opened = events.Photos.Count;
        events.NameText = "Ada's birthday";
        await events.RenameCommand.ExecuteAsync(null);
        _ = await SeedAsync(2);
        await RerunAsync();
        await events.RefreshCommand.ExecuteAsync(null);

        opened.ShouldBe(2);
        events.Moments.Select(moment => (moment.Title, moment.Details)).ShouldBe([("Ada's birthday", "3 photos")]);
    }

    [Fact]
    public async Task offer_the_open_event_as_an_album_that_follows_it()
    {
        _ = await SeedAsync(0, town: "London", country: "United Kingdom");
        var events = await EventsAsync();
        var closed = events.AlbumRules;

        await events.OpenCommand.ExecuteAsync(events.Moments[0]);

        closed.Any.ShouldBeFalse();
        events.AlbumName.ShouldBe("London, United Kingdom, Sunday, 14 July 2024");
        events.AlbumRules.ShouldBe(new AStarDev.PhotoAndFileManager.Albums.AlbumRules(EventId: events.Moments[0].Moment.Id));
        events.AlbumItems.ShouldBeEmpty();
    }

    [Fact]
    public async Task merge_ticked_events_and_keep_them_merged_through_a_rerun()
    {
        _ = await SeedAsync(0);
        _ = await SeedAsync(10);
        var events = await EventsAsync();

        foreach (var moment in events.Moments) moment.IsChecked = true;
        await events.MergeCommand.ExecuteAsync(null);
        _ = await SeedAsync(30);
        await RerunAsync();
        await events.RefreshCommand.ExecuteAsync(null);

        events.Moments.Select(moment => (moment.Dates, moment.Details)).ShouldBe([("Monday, 15 July 2024", "1 photos"), ("Sunday, 14 July 2024", "2 photos")]);
    }

    [Fact]
    public async Task split_an_event_at_a_photo_and_set_a_cover_keeping_both_through_a_rerun()
    {
        var first = await SeedAsync(0);
        _ = await SeedAsync(1);
        var third = await SeedAsync(2);
        var events = await EventsAsync();
        await events.OpenCommand.ExecuteAsync(events.Moments[0]);

        events.SelectedPhoto = events.Photos.Single(photo => photo.ItemId == third.ItemId);
        await events.SplitCommand.ExecuteAsync(null);
        events.CloseCommand.Execute(null);
        await events.OpenCommand.ExecuteAsync(events.Moments.Single(moment => moment.Details == "2 photos"));
        events.SelectedPhoto = events.Photos.Single(photo => photo.ItemId == first.ItemId);
        await events.SetCoverCommand.ExecuteAsync(null);
        await RerunAsync();
        await events.RefreshCommand.ExecuteAsync(null);

        events.Moments.Select(moment => moment.Details).ShouldBe(["1 photos", "2 photos"]);
        events.Moments[1].Moment.Cover.ShouldNotBeNull().ItemId.ShouldBe(first.ItemId);
    }

    [Fact]
    public async Task hide_an_event_marked_not_an_event_and_keep_its_photos_out_of_other_events()
    {
        _ = await SeedAsync(0);
        var events = await EventsAsync();
        await events.OpenCommand.ExecuteAsync(events.Moments[0]);

        await events.MarkNotAnEventCommand.ExecuteAsync(null);
        _ = await SeedAsync(1);
        await RerunAsync();
        await events.RefreshCommand.ExecuteAsync(null);

        events.IsOpen.ShouldBeFalse();
        events.Moments.Select(moment => moment.Details).ShouldBe(["1 photos"]);
    }

    public void Dispose() => temporary.Dispose();

    private EventFinder Finder()
        => new(temporary.Database, EventRules.Default, TripRules.Default, new PerceptualHashWorker(temporary.Database, 1, TimeProvider.System, NullLogger<PerceptualHashWorker>.Instance),
            TimeProvider.System, NullLogger<EventFinder>.Instance);

    private async Task RerunAsync() => _ = await Finder().RunAsync(Token);

    private async Task<EventsViewModel> EventsAsync()
    {
        await RerunAsync();
        var database = await temporary.MigratedAsync();
        var thumbnails = new ThumbnailCache(Path.Combine(Path.GetDirectoryName(database.Path)!, "thumbs"), long.MaxValue, TimeProvider.System);
        var events = new EventsViewModel(new EventStore(database), Finder(), thumbnails, English, CultureInfo.GetCultureInfo("en-GB"), _ => new FakeImage(), action => action());
        await events.RefreshCommand.ExecuteAsync(null);

        return events;
    }

    private async Task<Photo> SeedAsync(double hours, Guid? account = null, string? town = null, string? country = null)
    {
        var database = await temporary.MigratedAsync();
        var photo = new Photo
        {
            ItemId = Guid.NewGuid(), AccountId = account ?? Ada, AccountName = account == Bob ? "Bob" : "Ada", RelativePath = $"{Guid.NewGuid():N}.jpg", LocalHash = Guid.NewGuid().ToString(),
            DateTaken = Noon.AddHours(hours), DateTakenEstimated = false, Town = town, Country = country, MetadataState = ProcessingState.Done
        };
        await using var context = database.CreateContext();
        _ = context.Photos.Add(photo);
        _ = await context.SaveChangesAsync(Token);

        return photo;
    }

    private sealed class FakeImage : IImage
    {
        public Size Size => new(1, 1);

        public void Draw(DrawingContext context, Rect sourceRect, Rect destRect)
        {
        }
    }
}
