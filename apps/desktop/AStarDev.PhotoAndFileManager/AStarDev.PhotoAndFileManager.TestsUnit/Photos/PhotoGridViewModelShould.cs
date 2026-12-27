using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Photos;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Avalonia;
using Avalonia.Media;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Photos;

public sealed class PhotoGridViewModelShould : IDisposable
{
    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly RecordingFolderOpener folders = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task page_forward_newest_taken_first_with_ties_by_item_id_and_undated_last_across_page_boundaries()
    {
        await SeedAsync(
            Row(6, null), Row(2, new DateTime(2024, 1, 1)), Row(4, new DateTime(2023, 5, 5)), Row(7, null), Row(1, new DateTime(2024, 7, 14)), Row(3, new DateTime(2024, 1, 1)), Row(5, null));
        var grid = await GridAsync(pageSize: 2);

        var pages = new List<int> { grid.Photos.Count };
        while (grid.HasMore)
        {
            await grid.LoadMoreCommand.ExecuteAsync(null);
            pages.Add(grid.Photos.Count);
        }

        grid.Photos.Select(tile => tile.ItemId).ShouldBe([Id(1), Id(2), Id(3), Id(4), Id(5), Id(6), Id(7)]);
        pages.ShouldBe([2, 4, 6, 7]);
    }

    [Fact]
    public async Task stop_paging_once_a_page_comes_back_empty()
    {
        await SeedAsync(Row(1, new DateTime(2024, 1, 1)), Row(2, null));
        var grid = await GridAsync(pageSize: 2);

        grid.HasMore.ShouldBeTrue();
        await grid.LoadMoreCommand.ExecuteAsync(null);

        (grid.HasMore, grid.Photos.Count).ShouldBe((false, 2));
        await grid.LoadMoreCommand.ExecuteAsync(null);
        grid.Photos.Count.ShouldBe(2);
    }

    [Fact]
    public async Task keep_the_selection_when_more_pages_load()
    {
        await SeedAsync(Row(1, new DateTime(2024, 3, 1)), Row(2, new DateTime(2024, 2, 1)), Row(3, new DateTime(2024, 1, 1)));
        var grid = await GridAsync(pageSize: 2);
        grid.SelectedPhoto = grid.Photos[1];

        await grid.LoadMoreCommand.ExecuteAsync(null);

        grid.Photos.Count.ShouldBe(3);
        grid.SelectedPhoto.ShouldBeSameAs(grid.Photos[1]);
    }

    [Fact]
    public async Task step_through_the_viewer_loading_the_next_page_and_stopping_at_both_ends()
    {
        await SeedAsync(Row(1, new DateTime(2024, 3, 1)), Row(2, new DateTime(2024, 2, 1)), Row(3, new DateTime(2024, 1, 1)));
        var grid = await GridAsync(pageSize: 2);

        grid.OpenCommand.Execute(grid.Photos[0]);
        grid.PreviousCommand.CanExecute(null).ShouldBeFalse();
        await grid.NextCommand.ExecuteAsync(null);
        await grid.NextCommand.ExecuteAsync(null);

        (grid.ViewedPhoto?.ItemId, grid.SelectedPhoto?.ItemId, grid.Photos.Count).ShouldBe((Id(3), Id(3), 3));
        grid.NextCommand.CanExecute(null).ShouldBeFalse();
        grid.PreviousCommand.Execute(null);
        grid.ViewedPhoto?.ItemId.ShouldBe(Id(2));
        grid.CloseCommand.Execute(null);
        (grid.ViewedPhoto, grid.SelectedPhoto?.ItemId).ShouldBe((null, Id(2)));
    }

    [Fact]
    public async Task open_the_containing_folder_through_the_platform()
    {
        var path = Path.Combine("/photos", "2024", "beach.jpg");
        await SeedAsync(Row(1, new DateTime(2024, 1, 1), path), Row(2, new DateTime(2023, 1, 1), localPath: null));
        var grid = await GridAsync();

        grid.OpenCommand.Execute(grid.Photos[0]);
        grid.OpenFolderCommand.Execute(null);
        grid.OpenCommand.Execute(grid.Photos[1]);

        folders.Opened.ShouldBe([Path.Combine("/photos", "2024")]);
        grid.OpenFolderCommand.CanExecute(null).ShouldBeFalse();
    }

    [Fact]
    public async Task say_when_the_folder_cannot_be_opened()
    {
        await SeedAsync(Row(1, new DateTime(2024, 1, 1), "/photos/a.jpg"));
        folders.Failure = "xdg-open is not installed";
        var grid = await GridAsync();

        grid.OpenCommand.Execute(grid.Photos[0]);
        grid.OpenFolderCommand.Execute(null);

        grid.MessageText.ShouldBe("The folder could not be opened: xdg-open is not installed");
    }

    [Fact]
    public async Task star_a_photo_and_still_show_it_starred_after_a_refresh()
    {
        await SeedAsync(Row(1, new DateTime(2024, 1, 1)), Row(2, new DateTime(2023, 1, 1)));
        var grid = await GridAsync();

        grid.OpenCommand.Execute(grid.Photos[0]);
        await grid.ToggleFavouriteCommand.ExecuteAsync(grid.ViewedPhoto);
        grid.Photos[0].IsFavourite.ShouldBeTrue();
        await grid.RefreshCommand.ExecuteAsync(null);

        grid.Photos.Select(tile => tile.IsFavourite).ShouldBe([true, false]);
        (await new PhotoMarkStore(temporary.Database).FavouritesAsync(Token)).ShouldBeOfType<Ok<IReadOnlySet<Guid>, string>>().Value.ShouldBe([Id(1)]);
    }

    [Fact]
    public async Task unstar_a_favourite()
    {
        await SeedAsync(Row(1, new DateTime(2024, 1, 1)));
        _ = await new PhotoMarkStore(temporary.Database).SetFavouriteAsync(Id(1), true, Token);
        var grid = await GridAsync();
        grid.Photos[0].IsFavourite.ShouldBeTrue();

        await grid.ToggleFavouriteCommand.ExecuteAsync(grid.Photos[0]);
        await grid.RefreshCommand.ExecuteAsync(null);

        grid.Photos[0].IsFavourite.ShouldBeFalse();
    }

    [Fact]
    public async Task mark_a_photo_never_show_from_the_grid_and_keep_it_after_a_refresh()
    {
        await SeedAsync(Row(1, new DateTime(2024, 1, 1)), Row(2, new DateTime(2023, 1, 1)));
        var grid = await GridAsync();

        await grid.ToggleNeverShowCommand.ExecuteAsync(grid.Photos[1]);
        await grid.RefreshCommand.ExecuteAsync(null);

        grid.Photos.Select(tile => (tile.IsNeverShown, tile.IsFavourite)).ShouldBe([(false, false), (true, false)]);
        await grid.ToggleNeverShowCommand.ExecuteAsync(grid.Photos[1]);
        await grid.RefreshCommand.ExecuteAsync(null);
        grid.Photos[1].IsNeverShown.ShouldBeFalse();
    }

    [Fact]
    public async Task list_only_the_favourites_in_the_favourites_view()
    {
        await SeedAsync(Row(1, new DateTime(2024, 3, 1)), Row(2, new DateTime(2024, 2, 1)), Row(3, null), Row(4, null));
        var store = new PhotoMarkStore(temporary.Database);
        _ = await store.SetFavouriteAsync(Id(2), true, Token);
        _ = await store.SetFavouriteAsync(Id(4), true, Token);
        _ = await store.SetNeverShowAsync(Id(1), true, Token);
        var grid = await GridAsync(pageSize: 1);

        grid.FavouritesOnly = true;
        await grid.RefreshCommand.ExecuteAsync(null);
        while (grid.HasMore) await grid.LoadMoreCommand.ExecuteAsync(null);

        grid.Photos.Select(tile => tile.ItemId).ShouldBe([Id(2), Id(4)]);
        grid.Photos.ShouldAllBe(tile => tile.IsFavourite);
    }

    [Fact]
    public async Task say_when_there_are_no_favourites_yet()
    {
        await SeedAsync(Row(1, new DateTime(2024, 1, 1)));
        var grid = await GridAsync();

        grid.FavouritesOnly = true;
        await grid.RefreshCommand.ExecuteAsync(null);

        (grid.Photos.Count, grid.MessageText).ShouldBe((0, "No favourites yet. Star a photo to add it here."));
    }

    [Fact]
    public async Task describe_the_viewed_photo()
    {
        var photo = Row(1, new DateTime(2024, 7, 14, 18, 30, 5), "/photos/Pictures/a.jpg");
        (photo.DateTakenEstimated, photo.Size, photo.Width, photo.Height, photo.CameraMake, photo.CameraModel) = (true, 2_500_000, 4032, 3024, "Apple", "iPhone 15 Pro");
        (photo.Latitude, photo.Longitude, photo.AccountName) = (51.5007, -0.1246, "Personal");
        (photo.Town, photo.Region, photo.Country) = ("London", "England", "United Kingdom");
        await SeedAsync(photo, Row(2, null));
        var grid = await GridAsync();

        grid.OpenCommand.Execute(grid.Photos[0]);
        var described = grid.Details.Select(detail => (detail.Label, detail.Value)).ToList();
        grid.OpenCommand.Execute(grid.Photos[1]);

        described.ShouldBe([
            ("Date taken", "14/07/2024 18:30:05 (estimated)"), ("Size", "2.5 MB"), ("Dimensions", "4,032 × 3,024"), ("Camera", "Apple iPhone 15 Pro"),
            ("Place", "London, England, United Kingdom"), ("Location", "51.50070, -0.12460"), ("Account", "Personal"), ("Path", "/photos/Pictures/a.jpg")
        ]);
        grid.Details.Where(detail => detail.Label is "Date taken" or "Dimensions" or "Camera" or "Place" or "Location").ShouldAllBe(detail => detail.Value == "Unknown");
    }

    [Fact]
    public async Task start_again_from_the_newest_photo_on_refresh()
    {
        await SeedAsync(Row(2, new DateTime(2024, 1, 1)));
        var grid = await GridAsync();
        await SeedAsync(Row(1, new DateTime(2025, 1, 1)));

        await grid.RefreshCommand.ExecuteAsync(null);

        grid.Photos.Select(tile => tile.ItemId).ShouldBe([Id(1), Id(2)]);
    }

    public void Dispose() => temporary.Dispose();

    private static Guid Id(int number) => Guid.Parse($"00000000-0000-0000-0000-{number:D12}");

    private static Photo Row(int number, DateTime? taken, string? localPath = "/photos/photo.jpg")
        => new() { ItemId = Id(number), AccountName = "Personal", RelativePath = $"photo-{number}.jpg", LocalPath = localPath, LocalHash = "hash", DateTaken = taken };

    private async Task SeedAsync(params Photo[] photos)
    {
        _ = await temporary.MigratedAsync();
        await using var context = temporary.Database.CreateContext();
        context.Photos.AddRange(photos);
        _ = await context.SaveChangesAsync(Token);
    }

    private async Task<PhotoGridViewModel> GridAsync(int pageSize = PhotoGridViewModel.DefaultPageSize)
    {
        var thumbnails = new ThumbnailCache(Path.Combine(Path.GetDirectoryName(temporary.Database.Path)!, "thumbs"), long.MaxValue, TimeProvider.System);
        var grid = new PhotoGridViewModel(temporary.Database, new PhotoMarkStore(temporary.Database), thumbnails, folders, English, CultureInfo.GetCultureInfo("en-GB"), _ => new FakeImage(), action => action(), pageSize);
        await grid.LoadMoreCommand.ExecuteAsync(null);

        return grid;
    }

    private sealed class RecordingFolderOpener : IFolderOpener
    {
        public List<string> Opened { get; } = [];

        public string? Failure { get; set; }

        public Result<Unit, string> Open(string folder)
        {
            if (Failure is not null) return Failure;

            Opened.Add(folder);

            return Unit.Instance;
        }
    }

    private sealed class FakeImage : IImage
    {
        public Size Size => new(1, 1);

        public void Draw(DrawingContext context, Rect sourceRect, Rect destRect)
        {
        }
    }
}
