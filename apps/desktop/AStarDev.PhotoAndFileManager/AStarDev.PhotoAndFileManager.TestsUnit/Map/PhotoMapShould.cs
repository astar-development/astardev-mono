using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Map;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using AStarDev.PhotoAndFileManager.Timeline;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Map;

public sealed class PhotoMapShould : IDisposable
{
    private static readonly Guid Home = new("0000000a-0000-0000-0000-000000000000");
    private static readonly Guid Work = new("0000000b-0000-0000-0000-000000000000");

    private readonly TemporaryPhotoDatabase temporary = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task list_the_position_and_date_of_every_photo_with_a_gps_position_and_count_the_rest()
    {
        await SeedAsync(Row(1, new DateTime(2019, 6, 14), 36.72, -4.42), Row(2, null, 48.85, 2.29), Row(3, new DateTime(2019, 6, 15)), Row(4, null));

        var points = await PointsAsync();
        var unlocated = await UnlocatedAsync();

        points.OrderBy(point => point.ItemId).ShouldBe([new MapPoint(Id(1), 36.72, -4.42, new DateTime(2019, 6, 14)), new MapPoint(Id(2), 48.85, 2.29, null)]);
        unlocated.ShouldBe(2);
    }

    [Fact]
    public async Task apply_the_date_range_account_and_favourites_to_points_and_the_count_without_a_position()
    {
        await SeedAsync(
            Row(1, new DateTime(2019, 6, 14), 36.72, -4.42), Row(2, new DateTime(2020, 1, 1), 36.72, -4.42, Work), Row(3, null, 36.72, -4.42),
            Row(4, new DateTime(2019, 6, 20)), Row(5, new DateTime(2021, 1, 1)));
        _ = await new PhotoMarkStore(temporary.Database).SetFavouriteAsync(Id(1), true, Token);
        var june = new TimelineRange(new DateTime(2019, 6, 1), new DateTime(2019, 7, 1));

        (await Ids(june, new TimelineFilter())).ShouldBe("1 | 1");
        (await Ids(new TimelineRange(), new TimelineFilter(AccountId: Work))).ShouldBe("2 | 0");
        (await Ids(new TimelineRange(), new TimelineFilter(FavouritesOnly: true))).ShouldBe("1 | 0");
        (await Ids(new TimelineRange(), new TimelineFilter())).ShouldBe("1 2 3 | 2");
    }

    [Fact]
    public async Task read_photos_by_id_in_the_order_asked_with_their_marks()
    {
        await SeedAsync(Row(1, null, 1, 1), Row(2, null, 1, 1), Row(3, null, 1, 1));
        _ = await new PhotoMarkStore(temporary.Database).SetFavouriteAsync(Id(2), true, Token);

        var photos = (await new PhotoMap(temporary.Database).PhotosAsync([Id(3), Id(2)], Token)).ShouldBeOfType<Ok<IReadOnlyList<TimelinePhoto>, string>>().Value;

        photos.Select(photo => (photo.Photo.ItemId, photo.Mark?.Favourite ?? false)).ShouldBe([(Id(3), false), (Id(2), true)]);
    }

    public void Dispose() => temporary.Dispose();

    private static Guid Id(int number) => new($"00000000-0000-0000-0000-{number:D12}");

    private static Photo Row(int number, DateTime? taken, double? latitude = null, double? longitude = null, Guid? account = null) => new()
    {
        ItemId = Id(number),
        AccountId = account ?? Home,
        AccountName = "Home",
        RelativePath = $"Pictures/IMG_{number}.jpg",
        DateTaken = taken,
        DateTakenEstimated = taken is null ? null : false,
        Latitude = latitude,
        Longitude = longitude
    };

    private async Task SeedAsync(params Photo[] photos)
    {
        _ = await temporary.MigratedAsync();
        await using var context = temporary.Database.CreateContext();
        context.Photos.AddRange(photos);
        _ = await context.SaveChangesAsync(Token);
    }

    private async Task<IReadOnlyList<MapPoint>> PointsAsync(TimelineRange? range = null, TimelineFilter? filter = null)
        => (await new PhotoMap(temporary.Database).PointsAsync(range ?? new TimelineRange(), filter ?? new TimelineFilter(), Token)).ShouldBeOfType<Ok<IReadOnlyList<MapPoint>, string>>().Value;

    private async Task<int> UnlocatedAsync(TimelineRange? range = null, TimelineFilter? filter = null)
        => (await new PhotoMap(temporary.Database).UnlocatedCountAsync(range ?? new TimelineRange(), filter ?? new TimelineFilter(), Token)).ShouldBeOfType<Ok<int, string>>().Value;

    private async Task<string> Ids(TimelineRange range, TimelineFilter filter)
        => $"{string.Join(' ', (await PointsAsync(range, filter)).Select(point => point.ItemId.ToString()[^1..]).Order())} | {await UnlocatedAsync(range, filter)}";
}
