using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.Memories;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Memories;

public sealed class MemoryPickerShould : IDisposable
{
    // Noon on 12 December 2026, UTC, which is also the local time zone here.
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTime Today = Now.DateTime;

    private static readonly MemorySettings OnThisDayOnly = MemorySettings.Default with { FavouriteWeight = 0, ForgottenWeight = 0 };
    private static readonly MemorySettings FavouritesOnly = MemorySettings.Default with { OnThisDayWeight = 0, ForgottenWeight = 0 };
    private static readonly MemorySettings ForgottenOnly = MemorySettings.Default with { OnThisDayWeight = 0, FavouriteWeight = 0 };

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly FakeTimeProvider time = new(Now);

    public MemoryPickerShould() => time.SetLocalTimeZone(TimeZoneInfo.Utc);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task pick_photos_taken_on_this_day_in_earlier_years_but_not_this_year_or_on_other_days()
    {
        var lastYear = await SeedAsync("last-year", taken: Today.AddYears(-1));
        var tenYearsAgo = await SeedAsync("ten-years-ago", taken: Today.AddYears(-10));
        _ = await SeedAsync("this-morning", taken: Today.AddHours(-3));
        _ = await SeedAsync("a-week-off", taken: Today.AddYears(-1).AddDays(7));
        await SaveAsync(OnThisDayOnly with { ThinBelow = 1 });

        var groups = await TodayAsync(10);

        groups.Select(group => (group.Source, group.Year)).ShouldBe([(MemorySource.OnThisDay, (int?)2025), (MemorySource.OnThisDay, (int?)2016)]);
        groups.SelectMany(group => group.Photos).Select(photo => photo.ItemId).ShouldBe([lastYear.ItemId, tenYearsAgo.ItemId]);
    }

    [Fact]
    public async Task pick_photos_from_a_trip_under_way_around_this_day_in_an_earlier_year()
    {
        var onTrip = await SeedAsync("on-trip", taken: Today.AddYears(-5).AddDays(-6));
        var otherTrip = await SeedAsync("other-trip", taken: Today.AddYears(-5).AddMonths(-3));
        var mistaken = await SeedAsync("mistaken", taken: Today.AddYears(-5).AddDays(-6));
        await using (var context = temporary.Database.CreateContext())
        {
            context.Trips.AddRange(
                new PhotoTrip { Id = 1, Start = Today.AddYears(-5).AddDays(-7), End = Today.AddYears(-5).AddDays(2), Places = "Lisbon" },
                new PhotoTrip { Id = 2, Start = Today.AddYears(-5).AddMonths(-3).AddDays(-1), End = Today.AddYears(-5).AddMonths(-3).AddDays(1), Places = "Rome" });
            context.Events.AddRange(
                new PhotoEvent { Id = 1, Start = onTrip.DateTaken!.Value, End = onTrip.DateTaken!.Value, TripId = 1 },
                new PhotoEvent { Id = 2, Start = otherTrip.DateTaken!.Value, End = otherTrip.DateTaken!.Value, TripId = 2 },
                new PhotoEvent { Id = 3, Start = mistaken.DateTaken!.Value, End = mistaken.DateTaken!.Value, TripId = 1, NotAnEvent = true });
            _ = await context.SaveChangesAsync(Token);
            _ = await context.Photos.Where(photo => photo.ItemId == onTrip.ItemId).ExecuteUpdateAsync(setters => setters.SetProperty(photo => photo.EventId, 1), Token);
            _ = await context.Photos.Where(photo => photo.ItemId == otherTrip.ItemId).ExecuteUpdateAsync(setters => setters.SetProperty(photo => photo.EventId, 2), Token);
            _ = await context.Photos.Where(photo => photo.ItemId == mistaken.ItemId).ExecuteUpdateAsync(setters => setters.SetProperty(photo => photo.EventId, 3), Token);
        }

        await SaveAsync(OnThisDayOnly);

        var groups = await TodayAsync(10);

        groups.Select(group => (group.Source, group.Year)).ShouldBe([(MemorySource.TripAgo, (int?)2021)]);
        groups.Single().Photos.Select(photo => photo.ItemId).ShouldBe([onTrip.ItemId]);
    }

    [Fact]
    public async Task widen_on_this_day_to_three_days_either_side_when_the_day_itself_is_thin()
    {
        var onTheDay = await SeedAsync("on-the-day", taken: Today.AddYears(-1));
        var threeDaysBefore = await SeedAsync("three-days-before", taken: Today.AddYears(-2).AddDays(-3));
        var threeDaysAfter = await SeedAsync("three-days-after", taken: Today.AddYears(-3).AddDays(3));
        _ = await SeedAsync("four-days-after", taken: Today.AddYears(-1).AddDays(4));
        await SaveAsync(OnThisDayOnly with { ThinBelow = 2 });

        var picked = await PickedIdsAsync(10);

        picked.ShouldBe([onTheDay.ItemId, threeDaysBefore.ItemId, threeDaysAfter.ItemId], ignoreOrder: true);
    }

    [Fact]
    public async Task keep_to_the_day_itself_when_it_has_enough_photos()
    {
        var first = await SeedAsync("first", taken: Today.AddYears(-1));
        var second = await SeedAsync("second", taken: Today.AddYears(-2));
        _ = await SeedAsync("next-day", taken: Today.AddYears(-1).AddDays(1));
        await SaveAsync(OnThisDayOnly with { ThinBelow = 2 });

        (await PickedIdsAsync(10)).ShouldBe([first.ItemId, second.ItemId], ignoreOrder: true);
    }

    [Fact]
    public async Task widen_across_the_end_of_a_month()
    {
        time.SetUtcNow(new DateTimeOffset(2027, 3, 1, 12, 0, 0, TimeSpan.Zero));
        var endOfFebruary = await SeedAsync("end-of-february", taken: new DateTime(2024, 2, 27, 9, 0, 0));
        await SaveAsync(OnThisDayOnly with { ThinBelow = 1 });

        (await PickedIdsAsync(10)).ShouldBe([endOfFebruary.ItemId]);
    }

    [Fact]
    public async Task pick_favourites()
    {
        var favourite = await SeedAsync("favourite", taken: Today.AddDays(-10));
        _ = await SeedAsync("not-a-favourite", taken: Today.AddDays(-10));
        _ = await new PhotoMarkStore(temporary.Database).SetFavouriteAsync(favourite.ItemId, true, Token);
        await SaveAsync(FavouritesOnly);

        var group = (await TodayAsync(10)).ShouldHaveSingleItem();

        (group.Source, group.Year).ShouldBe((MemorySource.Favourite, (int?)2026));
        group.Photos.ShouldHaveSingleItem().ItemId.ShouldBe(favourite.ItemId);
    }

    [Fact]
    public async Task pick_forgotten_photos_taken_long_ago_and_not_shown_for_a_long_time()
    {
        var neverShown = await SeedAsync("never-shown", taken: Today.AddYears(-3).AddDays(40));
        var shownLongAgo = await SeedAsync("shown-long-ago", taken: Today.AddYears(-3).AddDays(41), lastShown: Now.AddDays(-400));
        _ = await SeedAsync("shown-lately", taken: Today.AddYears(-3).AddDays(42), lastShown: Now.AddDays(-100));
        _ = await SeedAsync("taken-lately", taken: Today.AddDays(-100));
        await SaveAsync(ForgottenOnly);

        var group = (await TodayAsync(10)).ShouldHaveSingleItem();

        group.Source.ShouldBe(MemorySource.Forgotten);
        group.Photos.Select(photo => photo.ItemId).ShouldBe([neverShown.ItemId, shownLongAgo.ItemId], ignoreOrder: true);
    }

    [Fact]
    public async Task draw_from_every_source_by_weight()
    {
        for (var number = 0; number < 30; number++)
        {
            _ = await SeedAsync($"on-this-day-{number}", taken: Today.AddYears(-1 - number));
            var favourite = await SeedAsync($"favourite-{number}", taken: Today.AddDays(-20 - number));
            _ = await new PhotoMarkStore(temporary.Database).SetFavouriteAsync(favourite.ItemId, true, Token);
        }

        await SaveAsync(MemorySettings.Default with { OnThisDayWeight = 9, FavouriteWeight = 1, ForgottenWeight = 0 });

        var groups = await TodayAsync(20);

        var bySource = groups.GroupBy(group => group.Source).ToDictionary(sources => sources.Key, sources => sources.Sum(group => group.Photos.Count));
        bySource.Values.Sum().ShouldBe(20);
        bySource[MemorySource.OnThisDay].ShouldBeGreaterThan(bySource.GetValueOrDefault(MemorySource.Favourite));
    }

    [Fact]
    public async Task never_pick_a_photo_marked_never_show()
    {
        var hidden = await SeedAsync("hidden", taken: Today.AddYears(-1));
        _ = await new PhotoMarkStore(temporary.Database).SetNeverShowAsync(hidden.ItemId, true, Token);
        _ = await new PhotoMarkStore(temporary.Database).SetFavouriteAsync(hidden.ItemId, true, Token);

        (await PickedIdsAsync(10)).ShouldBeEmpty();
    }

    [Fact]
    public async Task never_pick_a_photo_under_the_minimum_size_or_of_unknown_size()
    {
        var big = await SeedAsync("one-megapixel", taken: Today.AddYears(-1), width: 1000, height: 1000);
        _ = await SeedAsync("small", taken: Today.AddYears(-1), width: 1000, height: 999);
        _ = await SeedAsync("unknown", taken: Today.AddYears(-1), width: null, height: null);

        (await PickedIdsAsync(10)).ShouldBe([big.ItemId]);
    }

    [Fact]
    public async Task never_pick_a_photo_in_an_excluded_category()
    {
        var photo = await SeedAsync("photo", taken: Today.AddYears(-1), categories: ["Photo", "Place"]);
        _ = await SeedAsync("document", taken: Today.AddYears(-1), categories: ["Photo", "Document"]);
        _ = await SeedAsync("screenshot", taken: Today.AddYears(-1), categories: ["Screenshot"]);
        await SaveAsync(MemorySettings.Default with { ExcludedCategories = ["Document", "Screenshot", "Receipt"] });
        await temporary.TagAsync(photo.ItemId, ("Receipt", "till"));
        await temporary.SetStatusAsync("till", TermStatus.Ignored);

        (await PickedIdsAsync(10)).ShouldBe([photo.ItemId]);
    }

    [Fact]
    public async Task never_pick_a_photo_in_a_screenshots_folder_whatever_its_case_but_keep_one_only_named_like_it()
    {
        _ = await SeedAsync("Pictures/Screenshots/a", taken: Today.AddYears(-1));
        _ = await SeedAsync("x/SCREENSHOTS/b", taken: Today.AddYears(-1));
        var sunset = await SeedAsync("Pictures/screenshots-of-sunset", taken: Today.AddYears(-1));
        var named = await SeedAsync("Pictures/Screenshots", taken: Today.AddYears(-1));
        var picker = Picker();

        (await PickedIdsAsync(10)).ShouldBe([sunset.ItemId, named.ItemId], ignoreOrder: true);
        var one = await picker.PickOneAsync([], Token);
        _ = await picker.MarkShownAsync([((Option<MemoryPick>.Some)((Ok<Option<MemoryPick>, string>)one).Value).Value.Photo.ItemId], Token);
        var two = await picker.PickOneAsync([], Token);
        _ = await picker.MarkShownAsync([((Option<MemoryPick>.Some)((Ok<Option<MemoryPick>, string>)two).Value).Value.Photo.ItemId], Token);
        (await picker.PickOneAsync([], Token)).ShouldBeOfType<Ok<Option<MemoryPick>, string>>().Value.ShouldBeOfType<Option<MemoryPick>.None>();
    }

    [Fact]
    public async Task never_pick_a_photo_that_is_not_on_disk()
    {
        _ = await SeedAsync("remote-only", taken: Today.AddYears(-1), onDisk: false);

        (await PickedIdsAsync(10)).ShouldBeEmpty();
    }

    [Fact]
    public async Task pick_only_one_photo_of_a_set_of_similar_photos_or_a_burst()
    {
        var shots = new List<Photo>();
        for (var shot = 0; shot < 4; shot++) shots.Add(await SeedAsync($"burst-{shot}", taken: Today.AddYears(-1).AddSeconds(shot)));
        var other = await SeedAsync("other", taken: Today.AddYears(-1).AddHours(2));
        // A chain, as in a burst: the first and last shots are not paired with each other.
        await PairAsync(shots[0], shots[1]);
        await PairAsync(shots[1], shots[2]);
        await PairAsync(shots[2], shots[3]);

        var picked = await PickedIdsAsync(10);

        picked.Count.ShouldBe(2);
        picked.ShouldContain(other.ItemId);
        picked.Count(id => shots.Any(shot => shot.ItemId == id)).ShouldBe(1);
    }

    [Fact]
    public async Task pick_only_one_copy_of_a_set_of_exact_duplicates()
    {
        _ = await SeedAsync("copy-1", taken: Today.AddYears(-1), hash: "same");
        _ = await SeedAsync("copy-2", taken: Today.AddYears(-1), hash: "same");
        _ = await SeedAsync("copy-3", taken: Today.AddYears(-1), hash: "same");

        (await PickedIdsAsync(10)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task avoid_photos_shown_within_the_repeat_window_until_it_passes()
    {
        var shownLately = await SeedAsync("shown-lately", taken: Today.AddYears(-1), lastShown: Now.AddDays(-29));
        var shownBefore = await SeedAsync("shown-before", taken: Today.AddYears(-2), lastShown: Now.AddDays(-31));
        await SaveAsync(OnThisDayOnly with { RepeatAvoidDays = 30, ThinBelow = 1 });

        (await PickedIdsAsync(10)).ShouldBe([shownBefore.ItemId]);

        time.Advance(TimeSpan.FromDays(2));
        (await PickedIdsAsync(10)).ShouldContain(shownLately.ItemId);
    }

    [Fact]
    public async Task record_when_photos_were_shown()
    {
        var photo = await SeedAsync("photo", taken: Today.AddYears(-1));

        (await Picker().MarkShownAsync([photo.ItemId], Token)).ShouldBeOfType<Ok<Unit, string>>();

        (await temporary.PhotosAsync()).ShouldHaveSingleItem().LastShownUtc.ShouldBe(Now);
    }

    [Fact]
    public async Task keep_the_same_selection_all_day_even_after_it_is_marked_shown()
    {
        for (var number = 0; number < 20; number++) _ = await SeedAsync($"photo-{number}", taken: Today.AddYears(-1 - number));

        var morning = await PickedIdsAsync(5);
        _ = await Picker().MarkShownAsync(morning, Token);
        time.Advance(TimeSpan.FromHours(10));
        var evening = await PickedIdsAsync(5);

        evening.ShouldBe(morning);
    }

    [Fact]
    public async Task measure_the_days_cutoffs_from_midnight_so_no_photo_joins_the_selection_later_in_the_day()
    {
        // At noon these are just inside the forgotten and repeat cutoffs; measured from the time of day, both would join the selection by the evening.
        _ = await SeedAsync("taken-a-year-ago-this-evening", taken: Today.AddYears(-1).AddHours(6));
        _ = await SeedAsync("shown-thirty-days-ago-this-evening", taken: Today.AddYears(-2), lastShown: Now.AddDays(-30).AddHours(6));
        await SaveAsync(MemorySettings.Default with { OnThisDayWeight = 1, FavouriteWeight = 0, ForgottenWeight = 1, ThinBelow = 1 });

        var noon = await PickedIdsAsync(10);
        time.Advance(TimeSpan.FromHours(10));
        var evening = await PickedIdsAsync(10);

        evening.ShouldBe(noon);
    }

    [Fact]
    public async Task give_another_selection_on_refresh_and_on_the_next_day()
    {
        for (var number = 0; number < 20; number++) _ = await SeedAsync($"photo-{number}", taken: Today.AddYears(-1 - number));
        await SaveAsync(OnThisDayOnly);

        var first = await PickedIdsAsync(5);
        var refreshed = await PickedIdsAsync(5, refresh: 1);

        refreshed.ShouldNotBe(first);
        (await PickedIdsAsync(5, refresh: 1)).ShouldBe(refreshed);
    }

    [Fact]
    public async Task not_repeat_a_photo_picked_one_at_a_time_within_the_repeat_window()
    {
        var first = await SeedAsync("first", taken: Today.AddYears(-1));
        var second = await SeedAsync("second", taken: Today.AddYears(-2));
        var picker = Picker();

        var one = (await picker.PickOneAsync([], Token)).ShouldBeOfType<Ok<Option<MemoryPick>, string>>().Value.ShouldBeOfType<Option<MemoryPick>.Some>().Value.Photo.ItemId;
        _ = await picker.MarkShownAsync([one], Token);
        var two = (await picker.PickOneAsync([], Token)).ShouldBeOfType<Ok<Option<MemoryPick>, string>>().Value.ShouldBeOfType<Option<MemoryPick>.Some>().Value.Photo.ItemId;
        _ = await picker.MarkShownAsync([two], Token);

        new[] { one, two }.ShouldBe([first.ItemId, second.ItemId], ignoreOrder: true);
        (await picker.PickOneAsync([], Token)).ShouldBeOfType<Ok<Option<MemoryPick>, string>>().Value.ShouldBeOfType<Option<MemoryPick>.None>();
    }

    [Fact]
    public async Task apply_the_callers_filters_such_as_landscape_and_a_minimum_resolution()
    {
        _ = await SeedAsync("portrait", taken: Today.AddYears(-1), width: 1200, height: 1600);
        _ = await SeedAsync("rotated-portrait", taken: Today.AddYears(-1), width: 1600, height: 1200, orientation: 6);
        _ = await SeedAsync("small-landscape", taken: Today.AddYears(-1), width: 1600, height: 1000);
        var wide = await SeedAsync("wide", taken: Today.AddYears(-1), width: 2000, height: 1200);
        var rotated = await SeedAsync("rotated-landscape", taken: Today.AddYears(-2), width: 1200, height: 2000, orientation: 8);
        IReadOnlyList<System.Linq.Expressions.Expression<Func<Photo, bool>>> filters = [MemoryFilters.Landscape, MemoryFilters.AtLeast(1920, 1080)];
        var picker = Picker();

        var picked = new List<Guid>();
        while ((await picker.PickOneAsync(filters, Token)).ShouldBeOfType<Ok<Option<MemoryPick>, string>>().Value is Option<MemoryPick>.Some some)
        {
            picked.Add(some.Value.Photo.ItemId);
            _ = await picker.MarkShownAsync([some.Value.Photo.ItemId], Token);
        }

        picked.ShouldBe([wide.ItemId, rotated.ItemId], ignoreOrder: true);
    }

    [Fact]
    public async Task use_sensible_defaults_until_settings_are_saved_and_keep_what_is_saved()
    {
        var picker = Picker();

        (await picker.SettingsAsync(Token)).ShouldBeOfType<Ok<MemorySettings, string>>().Value.ShouldBe(MemorySettings.Default);
        MemorySettings.Default.ExcludedCategories.ShouldBe(["Document", "Pdf", "Spreadsheet", "Presentation", "Code"]);
        (MemorySettings.Default.MinimumMegapixels, MemorySettings.Default.RepeatAvoidDays, MemorySettings.Default.ForgottenDays, MemorySettings.Default.WidenDays)
            .ShouldBe((1.0, 30, 365, 3));

        var changed = MemorySettings.Default with { OnThisDayWeight = 5, MinimumMegapixels = 2.5, ExcludedCategories = ["Screenshot"] };
        (await picker.SaveSettingsAsync(changed, Token)).ShouldBeOfType<Ok<MemorySettings, string>>();

        var read = (await Picker().SettingsAsync(Token)).ShouldBeOfType<Ok<MemorySettings, string>>().Value;
        (read.OnThisDayWeight, read.MinimumMegapixels).ShouldBe((5, 2.5));
        read.ExcludedCategories.ShouldBe(["Screenshot"]);
    }

    [Fact]
    public async Task refuse_settings_out_of_range()
    {
        var picker = Picker();

        (await picker.SaveSettingsAsync(MemorySettings.Default with { OnThisDayWeight = 0, FavouriteWeight = 0, ForgottenWeight = 0 }, Token)).ShouldBeOfType<Fail<MemorySettings, string>>();
        (await picker.SaveSettingsAsync(MemorySettings.Default with { FavouriteWeight = -1 }, Token)).ShouldBeOfType<Fail<MemorySettings, string>>();
        (await picker.SaveSettingsAsync(MemorySettings.Default with { RepeatAvoidDays = -1 }, Token)).ShouldBeOfType<Fail<MemorySettings, string>>();
        (await picker.SaveSettingsAsync(MemorySettings.Default with { MinimumMegapixels = -0.5 }, Token)).ShouldBeOfType<Fail<MemorySettings, string>>();
    }

    public void Dispose() => temporary.Dispose();

    private MemoryPicker Picker(int seed = 7) => new(temporary.Database, time, new Random(seed));

    private async Task SaveAsync(MemorySettings settings) => (await Picker().SaveSettingsAsync(settings, Token)).ShouldBeOfType<Ok<MemorySettings, string>>();

    private async Task<IReadOnlyList<MemoryGroup>> TodayAsync(int count, int refresh = 0)
        => (await Picker().TodayAsync(count, refresh, Token)).ShouldBeOfType<Ok<IReadOnlyList<MemoryGroup>, string>>().Value;

    private async Task<List<Guid>> PickedIdsAsync(int count, int refresh = 0) => [.. (await TodayAsync(count, refresh)).SelectMany(group => group.Photos).Select(photo => photo.ItemId)];

    private async Task PairAsync(Photo first, Photo second)
    {
        await using var context = temporary.Database.CreateContext();
        var (low, high) = first.ItemId.CompareTo(second.ItemId) < 0 ? (first.ItemId, second.ItemId) : (second.ItemId, first.ItemId);
        _ = context.SimilarPairs.Add(new SimilarPair { FirstItemId = low, SecondItemId = high, Distance = 4 });
        _ = await context.SaveChangesAsync(Token);
    }

    private async Task<Photo> SeedAsync(
        string name,
        DateTime taken,
        int? width = 1600,
        int? height = 1200,
        int? orientation = null,
        IReadOnlyList<string>? categories = null,
        string? hash = null,
        DateTimeOffset? lastShown = null,
        bool onDisk = true)
    {
        _ = await temporary.MigratedAsync();
        var photo = new Photo
        {
            ItemId = Guid.NewGuid(), AccountId = Guid.NewGuid(), AccountName = "ada", RelativePath = $"{name}.jpg", LocalPath = onDisk ? $"/home/ada/OneDrive/{name}.jpg" : null, Size = 1_000,
            LocalHash = hash ?? name, DateTaken = taken, DateTakenEstimated = false, Width = width, Height = height, Orientation = orientation,
            LastShownUtc = lastShown, MetadataState = ProcessingState.Done
        };
        await using var context = temporary.Database.CreateContext();
        _ = context.Photos.Add(photo);
        _ = await context.SaveChangesAsync(Token);
        await temporary.TagAsync(photo.ItemId, [.. (categories ?? []).Select(category => (category, "term"))]);

        return photo;
    }
}
