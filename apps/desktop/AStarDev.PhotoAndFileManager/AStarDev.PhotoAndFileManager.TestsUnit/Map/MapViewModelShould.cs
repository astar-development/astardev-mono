using System.Globalization;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.Map;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Photos;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Avalonia;
using Avalonia.Media;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Map;

public sealed class MapViewModelShould : IDisposable
{
    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);
    private static readonly Guid Home = new("0000000a-0000-0000-0000-000000000000");
    private static readonly Guid Work = new("0000000b-0000-0000-0000-000000000000");

    private readonly TemporaryPhotoDatabase temporary = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task load_every_located_photo_count_the_unlocated_and_offer_every_account()
    {
        await SeedAsync(Malaga(1, new DateTime(2019, 6, 14)), Malaga(2, new DateTime(2019, 6, 15)), Paris(3, new DateTime(2020, 1, 1), Work), Row(4, new DateTime(2020, 1, 2)));

        var map = await OpenedAsync();

        map.Points.Select(point => Number(point.ItemId)).Order().ShouldBe([1, 2, 3]);
        map.UnlocatedText.ShouldBe("1 photo has no location, so is not on the map.");
        map.Accounts.Select(account => account.Name).ShouldBe(["All accounts", "Home", "Work"]);
        map.MessageText.ShouldBeEmpty();
    }

    [Fact]
    public async Task cluster_the_points_by_the_cell_size_the_view_asks_for()
    {
        await SeedAsync(Malaga(1, null), Malaga(2, null), Paris(3, null));
        var map = await OpenedAsync();

        map.Clusters(cellMetres: 100_000).Select(cluster => cluster.Points.Count).Order().ShouldBe([1, 2]);
        map.Clusters(cellMetres: 50_000_000).Single().Points.Count.ShouldBe(3);
    }

    [Fact]
    public async Task open_a_cluster_as_photo_tiles_newest_first_a_page_at_a_time()
    {
        await SeedAsync(Malaga(1, new DateTime(2019, 6, 14)), Malaga(2, new DateTime(2019, 6, 16)), Malaga(3, null), Malaga(4, new DateTime(2019, 6, 15)), Paris(5, new DateTime(2020, 1, 1)));
        var map = await OpenedAsync(pageSize: 2);
        var malaga = map.Clusters(cellMetres: 100_000).Single(cluster => cluster.Points.Count == 4);

        await map.OpenClusterCommand.ExecuteAsync(malaga);
        var firstPage = Numbers(map);
        await map.LoadMoreCommand.ExecuteAsync(null);

        firstPage.ShouldBe([2, 4]);
        Numbers(map).ShouldBe([2, 4, 1, 3]);
        map.HasMore.ShouldBeFalse();
        map.SelectionText.ShouldBe("4 photos here");
    }

    [Fact]
    public async Task list_the_photos_in_a_box_drawn_on_the_map()
    {
        await SeedAsync(Malaga(1, new DateTime(2019, 6, 14)), Paris(2, new DateTime(2020, 1, 1)), Row(3, new DateTime(2020, 1, 2)));
        var map = await OpenedAsync();

        await map.SelectBoxCommand.ExecuteAsync(new MapBox(South: 30, West: -10, North: 40, East: 0));

        Numbers(map).ShouldBe([1]);
        map.SelectionText.ShouldBe("1 photo here");
    }

    [Fact]
    public async Task apply_the_date_range_account_and_favourites_on_refresh_and_clear_the_listed_photos()
    {
        await SeedAsync(Malaga(1, new DateTime(2019, 6, 14, 18, 0, 0)), Malaga(2, new DateTime(2019, 6, 16)), Paris(3, new DateTime(2019, 6, 15), Work), Row(4, new DateTime(2019, 6, 14)));
        _ = await new PhotoMarkStore(temporary.Database).SetFavouriteAsync(Id(1), true, Token);
        var map = await OpenedAsync();
        await map.OpenClusterCommand.ExecuteAsync(map.Clusters(cellMetres: 100_000)[0]);

        (map.TakenFrom, map.TakenTo) = (new DateTime(2019, 6, 14), new DateTime(2019, 6, 15));
        await map.RefreshCommand.ExecuteAsync(null);
        var inJune = Located(map);
        map.Photos.ShouldBeEmpty();
        map.SelectedAccount = map.Accounts.Single(account => account.Id == Home);
        await map.RefreshCommand.ExecuteAsync(null);
        var atHome = Located(map);
        (map.TakenFrom, map.TakenTo, map.FavouritesOnly) = (null, null, true);
        await map.RefreshCommand.ExecuteAsync(null);

        inJune.ShouldBe("1 3 | 1 photo has no location, so is not on the map.");
        atHome.ShouldBe("1 | 1 photo has no location, so is not on the map.");
        Located(map).ShouldBe("1 | Every photo has a location.");
    }

    [Fact]
    public async Task say_when_no_photo_has_a_location()
    {
        await SeedAsync(Row(1, new DateTime(2019, 6, 14)));

        var map = await OpenedAsync();

        map.MessageText.ShouldBe("No photos with a location match the filters.");
    }

    public void Dispose() => temporary.Dispose();

    private static Guid Id(int number) => new($"00000000-0000-0000-0000-{number:D12}");

    private static int Number(Guid id) => int.Parse(id.ToString()[^12..], CultureInfo.InvariantCulture);

    private static List<int> Numbers(MapViewModel map) => [.. map.Photos.Select(tile => Number(tile.ItemId))];

    private static string Located(MapViewModel map) => $"{string.Join(' ', map.Points.Select(point => Number(point.ItemId)).Order())} | {map.UnlocatedText}";

    private static Photo Malaga(int number, DateTime? taken, Guid? account = null) => Row(number, taken, account, 36.72 + (number * 0.001), -4.42);

    private static Photo Paris(int number, DateTime? taken, Guid? account = null) => Row(number, taken, account, 48.85, 2.35);

    private static Photo Row(int number, DateTime? taken, Guid? account = null, double? latitude = null, double? longitude = null) => new()
    {
        ItemId = Id(number),
        AccountId = account ?? Home,
        AccountName = account == Work ? "Work" : "Home",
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

    private async Task<MapViewModel> OpenedAsync(int pageSize = MapViewModel.DefaultPageSize)
    {
        var thumbnails = new ThumbnailCache(Path.Combine(Path.GetDirectoryName(temporary.Database.Path)!, "thumbs"), long.MaxValue, TimeProvider.System);
        var map = new MapViewModel(
            new PhotoMap(temporary.Database), temporary.Database, new MapTiles(Path.Combine(Path.GetDirectoryName(temporary.Database.Path)!, "tiles"), 0),
            new PhotoMarkStore(temporary.Database), thumbnails, new NoFolders(), English, CultureInfo.GetCultureInfo("en-GB"),
            _ => new FakeImage(), action => action(), pageSize);
        await map.StartCommand.ExecuteAsync(null);

        return map;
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
