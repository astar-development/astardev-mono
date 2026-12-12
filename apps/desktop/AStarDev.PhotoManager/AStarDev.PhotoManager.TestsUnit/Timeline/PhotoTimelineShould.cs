using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.PhotoIndex;
using AStarDev.PhotoManager.TestsUnit.PhotoIndex;
using AStarDev.PhotoManager.Timeline;

namespace AStarDev.PhotoManager.TestsUnit.Timeline;

public sealed class PhotoTimelineShould : IDisposable
{
    private static readonly Guid Home = new("0000000a-0000-0000-0000-000000000000");
    private static readonly Guid Work = new("0000000b-0000-0000-0000-000000000000");

    private readonly TemporaryPhotoDatabase temporary = new();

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
        var timeline = new PhotoTimeline(temporary.Database);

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
    public async Task find_nothing_in_an_empty_index()
    {
        _ = await temporary.MigratedAsync();

        (await BucketsAsync(TimelineLevel.Year)).ShouldBeEmpty();
        (await PageAsync(new TimelineRange(), null, 10)).ShouldBeEmpty();
    }

    public void Dispose() => temporary.Dispose();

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

    private async Task SeedAsync(params Photo[] photos)
    {
        _ = await temporary.MigratedAsync();
        await using var context = temporary.Database.CreateContext();
        context.Photos.AddRange(photos);
        _ = await context.SaveChangesAsync(Token);
    }

    private async Task<IReadOnlyList<TimelineBucket>> BucketsAsync(TimelineLevel level, TimelineFilter? filter = null)
        => (await new PhotoTimeline(temporary.Database).BucketsAsync(level, filter ?? new TimelineFilter(), Token)).ShouldBeOfType<Ok<IReadOnlyList<TimelineBucket>, string>>().Value;

    private async Task<IReadOnlyList<TimelinePhoto>> PageAsync(TimelineRange range, TimelineCursor? after, int take, TimelineFilter? filter = null)
        => (await new PhotoTimeline(temporary.Database).PageAsync(range, after, take, filter ?? new TimelineFilter(), Token)).ShouldBeOfType<Ok<IReadOnlyList<TimelinePhoto>, string>>().Value;

    private async Task<string> FilteredAsync(TimelineFilter filter)
    {
        var page = await PageAsync(new TimelineRange(), null, 10, filter);
        var counted = (await BucketsAsync(TimelineLevel.Day, filter)).Sum(bucket => bucket.Count);
        var undated = (await new PhotoTimeline(temporary.Database).UndatedCountAsync(filter, Token)).ShouldBeOfType<Ok<int, string>>().Value;

        return $"{string.Join(' ', page.Select(photo => int.Parse(photo.Photo.ItemId.ToString()[^12..], CultureInfo.InvariantCulture)))} | {counted} | {undated}";
    }
}
