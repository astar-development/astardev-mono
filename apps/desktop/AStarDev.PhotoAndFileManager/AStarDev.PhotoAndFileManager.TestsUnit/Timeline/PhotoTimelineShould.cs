using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using AStarDev.PhotoAndFileManager.Timeline;
using Microsoft.Extensions.Time.Testing;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Timeline;

public sealed class PhotoTimelineShould : IDisposable
{
    private static readonly Guid Home = new("0000000a-0000-0000-0000-000000000000");
    private static readonly Guid Work = new("0000000b-0000-0000-0000-000000000000");

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task count_per_year_newest_first_with_the_newest_photo_as_cover()
    {
        await SeedAsync(Row(1, new DateTime(2019, 6, 14, 9, 0, 0)), Row(2, new DateTime(2019, 1, 2)), Row(3, new DateTime(2021, 3, 3)), Row(4, new DateTime(2019, 12, 31, 23, 59, 0)));

        var buckets = await BucketsAsync(TimelineLevel.Year);

        buckets.ShouldBe([new TimelineBucket(new DateOnly(2021, 1, 1), 1, Id(3)), new TimelineBucket(new DateOnly(2019, 1, 1), 3, Id(4))]);
    }

    [Fact]
    public async Task count_per_month_newest_first()
    {
        await SeedAsync(Row(1, new DateTime(2019, 6, 14)), Row(2, new DateTime(2019, 6, 1)), Row(3, new DateTime(2019, 7, 3)), Row(4, new DateTime(2018, 6, 20)));

        var buckets = await BucketsAsync(TimelineLevel.Month);

        buckets.Select(bucket => (bucket.Start, bucket.Count, bucket.CoverItemId))
            .ShouldBe([(new DateOnly(2019, 7, 1), 1, Id(3)), (new DateOnly(2019, 6, 1), 2, Id(1)), (new DateOnly(2018, 6, 1), 1, Id(4))]);
    }

    [Fact]
    public async Task count_per_day_by_the_camera_clock_whatever_the_time_zone()
    {
        await SeedAsync(
            Row(1, new DateTime(2019, 6, 14, 23, 30, 0), offsetMinutes: 600),
            Row(2, new DateTime(2019, 6, 15, 0, 10, 0), offsetMinutes: -300),
            Row(3, new DateTime(2019, 6, 15, 18, 0, 0)));

        var buckets = await BucketsAsync(TimelineLevel.Day);

        buckets.Select(bucket => (bucket.Start, bucket.Count)).ShouldBe([(new DateOnly(2019, 6, 15), 2), (new DateOnly(2019, 6, 14), 1)]);
    }

    [Fact]
    public async Task count_photos_with_only_a_fallback_date_or_no_date_apart_from_the_buckets()
    {
        await SeedAsync(Row(1, new DateTime(2019, 6, 14)), Row(2, new DateTime(2019, 6, 14), estimated: true), Row(3, null));
        var timeline = Timeline();

        var buckets = await BucketsAsync(TimelineLevel.Day);
        var undated = (await timeline.UndatedCountAsync(new TimelineFilter(), Token)).ShouldBeOfType<Ok<int, string>>().Value;
        var page = await PageAsync(new TimelineRange(), null, 10);

        buckets.ShouldBe([new TimelineBucket(new DateOnly(2019, 6, 14), 1, Id(1))]);
        undated.ShouldBe(2);
        page.Select(photo => photo.Photo.ItemId).ShouldBe([Id(1)]);
    }

    [Fact]
    public async Task page_newest_first_across_a_day_boundary_with_ties_broken_by_item_id()
    {
        await SeedAsync(
            Row(4, new DateTime(2019, 6, 13, 8, 0, 0)), Row(2, new DateTime(2019, 6, 14, 7, 0, 0)), Row(3, new DateTime(2019, 6, 14, 7, 0, 0)),
            Row(1, new DateTime(2019, 6, 14, 20, 0, 0)), Row(5, new DateTime(2019, 6, 13, 6, 0, 0)));

        var pages = new List<List<Guid>>();
        TimelineCursor? after = null;
        while (await PageAsync(new TimelineRange(), after, 2) is { Count: > 0 } page)
        {
            pages.Add([.. page.Select(photo => photo.Photo.ItemId)]);
            after = TimelineCursor.After(page[^1].Photo);
        }

        pages.ShouldBe([[Id(1), Id(2)], [Id(3), Id(4)], [Id(5)]]);
    }

    [Fact]
    public async Task page_only_the_photos_inside_the_date_range()
    {
        await SeedAsync(Row(1, new DateTime(2019, 6, 16)), Row(2, new DateTime(2019, 6, 15, 23, 59, 59)), Row(3, new DateTime(2019, 6, 14)), Row(4, new DateTime(2019, 6, 13, 23, 0, 0)));

        var page = await PageAsync(new TimelineRange(new DateTime(2019, 6, 14), new DateTime(2019, 6, 16)), null, 10);

        page.Select(photo => photo.Photo.ItemId).ShouldBe([Id(2), Id(3)]);
    }

    [Fact]
    public async Task apply_the_account_favourite_and_never_show_filters_to_buckets_undated_and_pages()
    {
        var day = new DateTime(2019, 6, 14);
        await SeedAsync(Row(1, day, account: Home), Row(2, day, account: Home), Row(3, day, account: Work), Row(4, day, account: Home), Row(5, null, account: Home), Row(6, null, account: Work));
        var marks = new PhotoMarkStore(temporary.Database);
        _ = await marks.SetFavouriteAsync(Id(1), true, Token);
        _ = await marks.SetFavouriteAsync(Id(3), true, Token);
        _ = await marks.SetNeverShowAsync(Id(2), true, Token);
        _ = await marks.SetFavouriteAsync(Id(5), true, Token);

        (await FilteredAsync(new TimelineFilter(AccountId: Home))).ShouldBe("1 2 4 | 3 | 1");
        (await FilteredAsync(new TimelineFilter(FavouritesOnly: true))).ShouldBe("1 3 | 2 | 1");
        (await FilteredAsync(new TimelineFilter(HideNeverShown: true))).ShouldBe("1 3 4 | 3 | 2");
        (await FilteredAsync(new TimelineFilter(Home, FavouritesOnly: true, HideNeverShown: true))).ShouldBe("1 | 1 | 1");
    }

    [Fact]
    public async Task filter_by_a_town_region_or_country_whatever_its_case()
    {
        var day = new DateTime(2019, 6, 14);
        await SeedAsync(
            Placed(Row(1, day), "Málaga", "Andalusia", "Spain"), Placed(Row(2, day), "Seville", "Andalusia", "Spain"), Placed(Row(3, day), "Madrid", "Madrid", "Spain"),
            Placed(Row(4, day), "Paris", "Île-de-France", "France"), Row(5, day), Placed(Row(6, null), "Málaga", "Andalusia", "Spain"));

        (await FilteredAsync(new TimelineFilter(Place: "málaga"))).ShouldBe("1 | 1 | 1");
        (await FilteredAsync(new TimelineFilter(Place: "Andalusia"))).ShouldBe("1 2 | 2 | 1");
        (await FilteredAsync(new TimelineFilter(Place: "SPAIN"))).ShouldBe("1 2 3 | 3 | 1");
        (await FilteredAsync(new TimelineFilter(Place: " "))).ShouldBe("1 2 3 4 5 | 5 | 1");
    }

    [Fact]
    public async Task list_every_town_region_and_country_once_in_order()
    {
        var day = new DateTime(2019, 6, 14);
        await SeedAsync(Placed(Row(1, day), "Málaga", "Andalusia", "Spain"), Placed(Row(2, day), "Madrid", "Madrid", "Spain"), Placed(Row(3, day), "Lyon", string.Empty, "France"), Row(4, day));

        var places = (await Timeline().PlacesAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<string>, string>>().Value;

        places.ShouldBe(["Andalusia", "France", "Lyon", "Madrid", "Málaga", "Spain"]);
    }

    [Fact]
    public async Task find_nothing_in_an_empty_index()
    {
        _ = await temporary.MigratedAsync();

        (await BucketsAsync(TimelineLevel.Year)).ShouldBeEmpty();
        (await PageAsync(new TimelineRange(), null, 10)).ShouldBeEmpty();
    }

    [Fact]
    public async Task treat_photos_dated_before_1990_or_after_today_as_undated()
    {
        await SeedAsync(Row(1, new DateTime(1990, 1, 1)), Row(2, new DateTime(1989, 12, 31, 23, 0, 0)), Row(3, new DateTime(2026, 12, 12, 23, 0, 0)), Row(4, new DateTime(2026, 12, 13)));

        var buckets = await BucketsAsync(TimelineLevel.Day);
        var undated = await UndatedAsync(null, 10);

        buckets.Select(bucket => bucket.CoverItemId).ShouldBe([Id(3), Id(1)]);
        undated.Select(photo => photo.Photo.ItemId).ShouldBe([Id(2), Id(4)]);
        (await Timeline().UndatedCountAsync(new TimelineFilter(), Token)).ShouldBeOfType<Ok<int, string>>().Value.ShouldBe(2);
    }

    [Fact]
    public async Task page_the_undated_photos_by_item_id_with_the_filters()
    {
        await SeedAsync(Row(3, null), Row(1, new DateTime(2019, 6, 14), estimated: true), Row(2, new DateTime(1970, 1, 1), account: Work), Row(4, new DateTime(2019, 6, 14)));

        var first = await UndatedAsync(null, 2);
        var second = await UndatedAsync(first[^1].Photo.ItemId, 2);
        var work = await UndatedAsync(null, 10, new TimelineFilter(Work));

        first.Select(photo => photo.Photo.ItemId).ShouldBe([Id(1), Id(2)]);
        second.Select(photo => photo.Photo.ItemId).ShouldBe([Id(3)]);
        work.Select(photo => photo.Photo.ItemId).ShouldBe([Id(2)]);
    }

    [Fact]
    public async Task put_a_photo_on_the_timeline_at_the_date_set_for_it_whatever_the_file_says_and_take_it_off_when_cleared()
    {
        await SeedAsync(Row(1, new DateTime(2019, 6, 14), estimated: true), Row(2, new DateTime(1970, 1, 1)), Row(3, null));
        var timeline = Timeline();

        (await timeline.SetDatesAsync(new Dictionary<Guid, DateTime?> { [Id(1)] = new DateTime(2019, 6, 1, 12, 0, 0), [Id(2)] = new DateTime(1985, 7, 1, 9, 0, 0) }, Token))
            .ShouldBeOfType<Ok<Unit, string>>();
        await using (var context = temporary.Database.CreateContext())
        {
            // Reading the metadata again changes DateTaken, not the date set.
            (await context.Photos.FindAsync([Id(1)], Token))!.DateTaken = new DateTime(2020, 1, 1);
            _ = await context.SaveChangesAsync(Token);
        }

        var set = await BucketsAsync(TimelineLevel.Day);
        _ = await timeline.SetDatesAsync(new Dictionary<Guid, DateTime?> { [Id(1)] = null }, Token);
        var cleared = await UndatedAsync(null, 10);

        set.Select(bucket => (bucket.Start, bucket.CoverItemId)).ShouldBe([(new DateOnly(2019, 6, 1), Id(1)), (new DateOnly(1985, 7, 1), Id(2))]);
        cleared.Select(photo => photo.Photo.ItemId).ShouldBe([Id(1), Id(3)]);
    }

    public void Dispose() => temporary.Dispose();

    private PhotoTimeline Timeline() => new(temporary.Database, clock);

    private async Task<IReadOnlyList<TimelinePhoto>> UndatedAsync(Guid? after, int take, TimelineFilter? filter = null)
        => (await Timeline().UndatedPageAsync(after, take, filter ?? new TimelineFilter(), Token)).ShouldBeOfType<Ok<IReadOnlyList<TimelinePhoto>, string>>().Value;

    private static Guid Id(int number) => new($"00000000-0000-0000-0000-{number:D12}");

    private static Photo Row(int number, DateTime? taken, bool estimated = false, int? offsetMinutes = null, Guid? account = null) => new()
    {
        ItemId = Id(number),
        AccountId = account ?? Home,
        AccountName = "Home",
        RelativePath = $"Pictures/IMG_{number}.jpg",
        DateTaken = taken,
        DateTakenEstimated = taken is null ? null : estimated,
        DateTakenOffsetMinutes = offsetMinutes
    };

    private static Photo Placed(Photo photo, string town, string region, string country)
    {
        (photo.Town, photo.Region, photo.Country) = (town, region, country);

        return photo;
    }

    private async Task SeedAsync(params Photo[] photos)
    {
        _ = await temporary.MigratedAsync();
        await using var context = temporary.Database.CreateContext();
        context.Photos.AddRange(photos);
        _ = await context.SaveChangesAsync(Token);
    }

    private async Task<IReadOnlyList<TimelineBucket>> BucketsAsync(TimelineLevel level, TimelineFilter? filter = null)
        => (await Timeline().BucketsAsync(level, filter ?? new TimelineFilter(), Token)).ShouldBeOfType<Ok<IReadOnlyList<TimelineBucket>, string>>().Value;

    private async Task<IReadOnlyList<TimelinePhoto>> PageAsync(TimelineRange range, TimelineCursor? after, int take, TimelineFilter? filter = null)
        => (await Timeline().PageAsync(range, after, take, filter ?? new TimelineFilter(), Token)).ShouldBeOfType<Ok<IReadOnlyList<TimelinePhoto>, string>>().Value;

    private async Task<string> FilteredAsync(TimelineFilter filter)
    {
        var page = await PageAsync(new TimelineRange(), null, 10, filter);
        var counted = (await BucketsAsync(TimelineLevel.Day, filter)).Sum(bucket => bucket.Count);
        var undated = (await Timeline().UndatedCountAsync(filter, Token)).ShouldBeOfType<Ok<int, string>>().Value;

        return $"{string.Join(' ', page.Select(photo => int.Parse(photo.Photo.ItemId.ToString()[^12..], CultureInfo.InvariantCulture)))} | {counted} | {undated}";
    }
}
