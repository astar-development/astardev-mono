using System.Globalization;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Photos;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using AStarDev.PhotoAndFileManager.Timeline;
using Avalonia;
using Avalonia.Media;
using Microsoft.Extensions.Time.Testing;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Timeline;

public sealed class TimelineViewModelShould : IDisposable
{
    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);
    private static readonly Guid Home = new("0000000a-0000-0000-0000-000000000000");
    private static readonly Guid Work = new("0000000b-0000-0000-0000-000000000000");

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task group_the_photos_under_day_headers_newest_first_and_offer_every_account()
    {
        await SeedAsync(
            Row(1, new DateTime(2019, 6, 15, 18, 0, 0)), Row(2, new DateTime(2019, 6, 15, 9, 0, 0), account: Work), Row(3, new DateTime(2019, 6, 14, 12, 0, 0)), Row(4, null));

        var timeline = await OpenedAsync();

        Layout(timeline).ShouldBe("Saturday 15 June 2019, 2 photos: 1 2 | Friday 14 June 2019, 1 photo: 3");
        timeline.Accounts.Select(account => account.Name).ShouldBe(["All accounts", "Home", "Work"]);
        timeline.SelectedAccount.ShouldBe(timeline.Accounts[0]);
        (timeline.Level, timeline.IsDayLevel, timeline.MessageText).ShouldBe((TimelineLevel.Day, true, string.Empty));
    }

    [Fact]
    public async Task name_each_day_after_its_event_or_else_its_trip_but_not_after_a_mistaken_event()
    {
        _ = await temporary.MigratedAsync();
        await using (var context = temporary.Database.CreateContext())
        {
            context.Trips.Add(new PhotoTrip { Id = 1, Start = new DateTime(2019, 6, 13), End = new DateTime(2019, 6, 16), Places = "Lisbon, Portugal" });
            context.Events.AddRange(
                new PhotoEvent { Id = 1, Start = new DateTime(2019, 6, 15), End = new DateTime(2019, 6, 15), TripId = 1, Name = "Tom's wedding" },
                new PhotoEvent { Id = 2, Start = new DateTime(2019, 6, 14), End = new DateTime(2019, 6, 14), TripId = 1 },
                new PhotoEvent { Id = 3, Start = new DateTime(2019, 6, 12), End = new DateTime(2019, 6, 12), Name = "Mistake", NotAnEvent = true });
            _ = await context.SaveChangesAsync(Token);
        }

        Photo InEvent(Photo photo, long eventId)
        {
            photo.EventId = eventId;
            return photo;
        }

        await SeedAsync(
            InEvent(Row(1, new DateTime(2019, 6, 15, 18, 0, 0)), 1), InEvent(Row(2, new DateTime(2019, 6, 14, 12, 0, 0)), 2), InEvent(Row(3, new DateTime(2019, 6, 12, 12, 0, 0)), 3),
            Row(4, new DateTime(2019, 6, 11, 12, 0, 0)));

        var timeline = await OpenedAsync();

        timeline.Days.Select(day => day.Header).ShouldBe([
            "Saturday 15 June 2019, 1 photo · Tom's wedding", "Friday 14 June 2019, 1 photo · Lisbon, Portugal", "Wednesday 12 June 2019, 1 photo", "Tuesday 11 June 2019, 1 photo"
        ]);
    }

    [Fact]
    public async Task keep_a_day_whole_when_it_spans_pages_and_count_it_in_full_from_the_start()
    {
        await SeedAsync(Row(1, new DateTime(2019, 6, 15, 18, 0, 0)), Row(2, new DateTime(2019, 6, 15, 12, 0, 0)), Row(3, new DateTime(2019, 6, 15, 9, 0, 0)), Row(4, new DateTime(2019, 6, 14)));
        var timeline = await OpenedAsync(pageSize: 2);

        Layout(timeline).ShouldBe("Saturday 15 June 2019, 3 photos: 1 2");
        await timeline.LoadMoreCommand.ExecuteAsync(null);
        await timeline.LoadMoreCommand.ExecuteAsync(null);

        Layout(timeline).ShouldBe("Saturday 15 June 2019, 3 photos: 1 2 3 | Friday 14 June 2019, 1 photo: 4");
        timeline.HasMore.ShouldBeFalse();
    }

    [Fact]
    public async Task zoom_out_to_years_and_months_each_with_its_newest_photo_as_cover()
    {
        await SeedAsync(Row(1, new DateTime(2021, 3, 3)), Row(2, new DateTime(2019, 12, 31)), Row(3, new DateTime(2019, 6, 14)), Row(4, new DateTime(2019, 6, 1)));
        var timeline = await OpenedAsync();

        await timeline.ShowLevelCommand.ExecuteAsync(TimelineLevel.Year);
        var years = Buckets(timeline);
        await timeline.ShowLevelCommand.ExecuteAsync(TimelineLevel.Month);

        years.ShouldBe("2021, 1 photo, cover 1 | 2019, 3 photos, cover 2");
        Buckets(timeline).ShouldBe("March 2021, 1 photo, cover 1 | December 2019, 1 photo, cover 2 | June 2019, 2 photos, cover 3");
        (timeline.Level, timeline.IsDayLevel).ShouldBe((TimelineLevel.Month, false));
    }

    [Fact]
    public async Task zoom_in_from_a_year_to_its_newest_month_and_from_a_month_to_its_days()
    {
        await SeedAsync(Row(1, new DateTime(2021, 3, 3)), Row(2, new DateTime(2019, 12, 31)), Row(3, new DateTime(2019, 6, 14)), Row(4, new DateTime(2018, 6, 1)));
        var timeline = await OpenedAsync();
        await timeline.ShowLevelCommand.ExecuteAsync(TimelineLevel.Year);

        await timeline.OpenBucketCommand.ExecuteAsync(timeline.Buckets[1]);

        timeline.Level.ShouldBe(TimelineLevel.Month);
        timeline.ScrollTarget.ShouldBeSameAs(timeline.Buckets[1]);
        timeline.Buckets[1].Label.ShouldBe("December 2019");

        await timeline.OpenBucketCommand.ExecuteAsync(timeline.Buckets[1]);

        timeline.Level.ShouldBe(TimelineLevel.Day);
        Layout(timeline).ShouldBe("Tuesday 31 December 2019, 1 photo: 2 | Friday 14 June 2019, 1 photo: 3 | Friday 1 June 2018, 1 photo: 4");
    }

    [Fact]
    public async Task jump_to_a_date_and_list_from_the_end_of_that_day()
    {
        await SeedAsync(Row(1, new DateTime(2019, 6, 16)), Row(2, new DateTime(2019, 6, 15, 23, 0, 0)), Row(3, new DateTime(2019, 6, 14)));
        var timeline = await OpenedAsync();
        await timeline.ShowLevelCommand.ExecuteAsync(TimelineLevel.Year);

        timeline.JumpDate = new DateTime(2019, 6, 15);
        await timeline.JumpCommand.ExecuteAsync(null);

        timeline.Level.ShouldBe(TimelineLevel.Day);
        Layout(timeline).ShouldBe("Saturday 15 June 2019, 1 photo: 2 | Friday 14 June 2019, 1 photo: 3");
    }

    [Fact]
    public async Task scrub_by_year_and_month_down_the_side()
    {
        await SeedAsync(Row(1, new DateTime(2021, 3, 3)), Row(2, new DateTime(2019, 12, 31)), Row(3, new DateTime(2019, 6, 14)), Row(4, new DateTime(2019, 6, 1)));
        var timeline = await OpenedAsync();

        string.Join(" ", timeline.Scrubber.Select(entry => entry.IsYear ? $"[{entry.Label}]" : entry.Label)).ShouldBe("[2021] Mar [2019] Dec Jun");
        await timeline.ScrubCommand.ExecuteAsync(timeline.Scrubber.Single(entry => entry.Label == "Jun"));

        Layout(timeline).ShouldBe("Friday 14 June 2019, 1 photo: 3 | Saturday 1 June 2019, 1 photo: 4");
        await timeline.ScrubCommand.ExecuteAsync(timeline.Scrubber.Single(entry => entry.Label == "2019"));
        Layout(timeline).ShouldStartWith("Tuesday 31 December 2019");
    }

    [Fact]
    public async Task apply_the_account_favourite_and_never_show_filters_on_refresh()
    {
        await SeedAsync(Row(1, new DateTime(2019, 6, 15)), Row(2, new DateTime(2019, 6, 15), account: Work), Row(3, new DateTime(2019, 6, 14)));
        var marks = new PhotoMarkStore(temporary.Database);
        _ = await marks.SetFavouriteAsync(Id(1), true, Token);
        _ = await marks.SetFavouriteAsync(Id(2), true, Token);
        _ = await marks.SetNeverShowAsync(Id(1), true, Token);
        var timeline = await OpenedAsync();

        timeline.FavouritesOnly = true;
        await timeline.RefreshCommand.ExecuteAsync(null);
        var favourites = Layout(timeline);
        timeline.HideNeverShown = true;
        await timeline.RefreshCommand.ExecuteAsync(null);
        var shown = Layout(timeline);
        timeline.SelectedAccount = timeline.Accounts.Single(account => account.Id == Home);
        await timeline.RefreshCommand.ExecuteAsync(null);

        favourites.ShouldBe("Saturday 15 June 2019, 2 photos: 1 2");
        shown.ShouldBe("Saturday 15 June 2019, 1 photo: 2");
        Layout(timeline).ShouldBeEmpty();
        timeline.MessageText.ShouldBe("No photos on the timeline.");
    }

    [Fact]
    public async Task offer_every_place_and_filter_by_the_one_typed_on_refresh()
    {
        var spain = Row(1, new DateTime(2019, 6, 15));
        (spain.Town, spain.Region, spain.Country) = ("Málaga", "Andalusia", "Spain");
        var france = Row(2, new DateTime(2019, 6, 14));
        (france.Town, france.Region, france.Country) = ("Paris", "Île-de-France", "France");
        await SeedAsync(spain, france, Row(3, new DateTime(2019, 6, 13)));
        var timeline = await OpenedAsync();

        timeline.Place = "spain";
        await timeline.RefreshCommand.ExecuteAsync(null);

        timeline.Places.ShouldBe(["Andalusia", "France", "Île-de-France", "Málaga", "Paris", "Spain"]);
        Layout(timeline).ShouldBe("Saturday 15 June 2019, 1 photo: 1");
    }

    [Fact]
    public async Task step_the_viewer_through_the_timeline_across_days_and_pages()
    {
        await SeedAsync(Row(1, new DateTime(2019, 6, 15, 18, 0, 0)), Row(2, new DateTime(2019, 6, 15, 9, 0, 0)), Row(3, new DateTime(2019, 6, 14)));
        var timeline = await OpenedAsync(pageSize: 2);

        timeline.OpenCommand.Execute(timeline.Days[0].Photos[1]);
        await timeline.NextCommand.ExecuteAsync(null);

        timeline.ViewedPhoto?.ItemId.ShouldBe(Id(3));
        timeline.NextCommand.CanExecute(null).ShouldBeFalse();
        timeline.PreviousCommand.Execute(null);
        timeline.ViewedPhoto?.ItemId.ShouldBe(Id(2));
    }

    [Fact]
    public async Task list_the_undated_photos_in_a_bucket_of_their_own()
    {
        await SeedAsync(Row(1, new DateTime(2019, 6, 15)), Row(2, null), Row(3, new DateTime(1970, 1, 1)), Row(4, new DateTime(2019, 6, 14), estimated: true));
        var timeline = await OpenedAsync(pageSize: 2);

        timeline.UndatedText.ShouldBe("Undated (3)");
        await timeline.ShowUndatedCommand.ExecuteAsync(null);
        await timeline.LoadMoreCommand.ExecuteAsync(null);

        Layout(timeline).ShouldBe("Undated, 3 photos: 2 3 4");
        (timeline.IsUndated, timeline.HasMore).ShouldBe((true, false));
    }

    [Fact]
    public async Task set_a_date_for_the_picked_photos_keeping_their_time_of_day_and_move_them_onto_the_timeline()
    {
        await SeedAsync(Row(1, new DateTime(2019, 6, 15)), Row(2, new DateTime(1970, 1, 1, 8, 30, 0)), Row(3, null), Row(4, new DateTime(2019, 6, 14), estimated: true));
        var timeline = await OpenedAsync();
        await timeline.ShowUndatedCommand.ExecuteAsync(null);

        timeline.IsPicking = true;
        timeline.OpenCommand.Execute(timeline.Days[0].Photos[0]);
        timeline.OpenCommand.Execute(timeline.Days[0].Photos[1]);
        timeline.NewDate = new DateTime(2018, 3, 4);
        await timeline.SetDateCommand.ExecuteAsync(null);

        timeline.IsViewerOpen.ShouldBeFalse();
        Layout(timeline).ShouldBe("Undated, 1 photo: 4");
        timeline.UndatedText.ShouldBe("Undated (1)");
        await timeline.ShowLevelCommand.ExecuteAsync(TimelineLevel.Day);
        Layout(timeline).ShouldBe("Saturday 15 June 2019, 1 photo: 1 | Sunday 4 March 2018, 2 photos: 3 2");
        timeline.Days[1].Photos[1].Photo.TimelineDate.ShouldBe(new DateTime(2018, 3, 4, 8, 30, 0));
        timeline.Days[1].Photos[0].Photo.TimelineDate.ShouldBe(new DateTime(2018, 3, 4, 12, 0, 0));
    }

    [Fact]
    public async Task set_and_clear_the_date_of_the_photo_opened_last_when_none_is_picked()
    {
        await SeedAsync(Row(1, new DateTime(2019, 6, 15, 18, 0, 0)), Row(2, new DateTime(2019, 6, 14)));
        var timeline = await OpenedAsync();
        timeline.OpenCommand.Execute(timeline.Days[0].Photos[0]);
        timeline.CloseCommand.Execute(null);

        timeline.NewDate = new DateTime(2001, 1, 1);
        await timeline.SetDateCommand.ExecuteAsync(null);
        var set = Layout(timeline);
        timeline.OpenCommand.Execute(timeline.Days[1].Photos[0]);
        await timeline.ClearDateCommand.ExecuteAsync(null);

        set.ShouldBe("Friday 14 June 2019, 1 photo: 2 | Monday 1 January 2001, 1 photo: 1");
        Layout(timeline).ShouldBe("Saturday 15 June 2019, 1 photo: 1 | Friday 14 June 2019, 1 photo: 2");
    }

    [Fact]
    public async Task refuse_a_date_in_the_future_or_with_nothing_to_set_it_on()
    {
        await SeedAsync(Row(1, null));
        var timeline = await OpenedAsync();
        await timeline.ShowUndatedCommand.ExecuteAsync(null);

        timeline.NewDate = new DateTime(2026, 12, 12);
        await timeline.SetDateCommand.ExecuteAsync(null);
        timeline.MessageText.ShouldBe("Pick photos, or open one, to set its date.");

        timeline.IsPicking = true;
        timeline.OpenCommand.Execute(timeline.Days[0].Photos[0]);
        timeline.NewDate = new DateTime(2026, 12, 13);
        await timeline.SetDateCommand.ExecuteAsync(null);

        timeline.MessageText.ShouldBe("The date cannot be after today.");
        Layout(timeline).ShouldBe("Undated, 1 photo: 1");
    }

    public void Dispose() => temporary.Dispose();

    private static Guid Id(int number) => new($"00000000-0000-0000-0000-{number:D12}");

    private static int Number(Guid id) => int.Parse(id.ToString()[^12..], CultureInfo.InvariantCulture);

    private static string Layout(TimelineViewModel timeline)
        => string.Join(" | ", timeline.Days.Select(day => $"{day.Header}: {string.Join(' ', day.Photos.Select(tile => Number(tile.ItemId)))}"));

    private static string Buckets(TimelineViewModel timeline)
        => string.Join(" | ", timeline.Buckets.Select(bucket => $"{bucket.Label}, {bucket.CountText}, cover {Number(bucket.Cover.ItemId)}"));

    private static Photo Row(int number, DateTime? taken, Guid? account = null, bool estimated = false) => new()
    {
        ItemId = Id(number),
        AccountId = account ?? Home,
        AccountName = account == Work ? "Work" : "Home",
        RelativePath = $"Pictures/IMG_{number}.jpg",
        DateTaken = taken,
        DateTakenEstimated = taken is null ? null : estimated
    };

    private async Task SeedAsync(params Photo[] photos)
    {
        _ = await temporary.MigratedAsync();
        await using var context = temporary.Database.CreateContext();
        context.Photos.AddRange(photos);
        _ = await context.SaveChangesAsync(Token);
    }

    private async Task<TimelineViewModel> OpenedAsync(int pageSize = TimelineViewModel.DefaultPageSize)
    {
        var thumbnails = new ThumbnailCache(Path.Combine(Path.GetDirectoryName(temporary.Database.Path)!, "thumbs"), long.MaxValue, TimeProvider.System);
        var timeline = new TimelineViewModel(
            new PhotoTimeline(temporary.Database, clock), temporary.Database, clock, new PhotoMarkStore(temporary.Database), thumbnails, new NoFolders(), English, CultureInfo.GetCultureInfo("en-GB"),
            _ => new FakeImage(), action => action(), pageSize);
        await timeline.StartCommand.ExecuteAsync(null);

        return timeline;
    }

    private sealed class NoFolders : IFolderOpener
    {
        public AStarDev.FunctionalParadigm.Result<AStarDev.FunctionalParadigm.Unit, string> Open(string folder) => AStarDev.FunctionalParadigm.Unit.Instance;
    }

    private sealed class FakeImage : IImage
    {
        public Size Size => new(1, 1);

        public void Draw(DrawingContext context, Rect sourceRect, Rect destRect)
        {
        }
    }
}
