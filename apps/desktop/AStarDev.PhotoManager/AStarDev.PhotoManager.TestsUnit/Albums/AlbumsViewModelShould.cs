using System.Globalization;
using AStarDev.PhotoManager.Albums;
using AStarDev.PhotoManager.Application;
using AStarDev.PhotoManager.Export;
using AStarDev.PhotoManager.Localisation;
using AStarDev.PhotoManager.PhotoIndex;
using AStarDev.PhotoManager.Photos;
using AStarDev.PhotoManager.TestsUnit.PhotoIndex;
using Avalonia;
using Avalonia.Media;
using Microsoft.Extensions.Time.Testing;

namespace AStarDev.PhotoManager.TestsUnit.Albums;

public sealed class AlbumsViewModelShould : IDisposable
{
    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);
    private static readonly Guid Ada = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid Bob = Guid.Parse("00000000-0000-0000-0000-00000000000b");

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly Folders folders = new();
    private readonly FakeTimeProvider time = new(new DateTimeOffset(2026, 7, 14, 9, 0, 0, TimeSpan.Zero));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task create_an_album_from_the_rules_and_open_it()
    {
        _ = await SeedAsync("spain", country: "Spain");
        _ = await SeedAsync("home");
        var albums = await AlbumsAsync();

        albums.EditName = "Spain";
        albums.EditPlace = "spain";
        await albums.SaveCommand.ExecuteAsync(null);

        albums.Albums.Select(album => (album.Name, album.CountText)).ShouldBe([("Spain", "1 photos")]);
        albums.SelectedAlbum.ShouldNotBeNull().Name.ShouldBe("Spain");
        albums.Photos.Select(photo => photo.Photo.RelativePath).ShouldBe(["spain.jpg"]);
        albums.MessageText.ShouldBeEmpty();
    }

    [Fact]
    public async Task edit_an_album_s_rules_and_show_its_new_photos()
    {
        _ = await SeedAsync("spain", country: "Spain");
        _ = await SeedAsync("bob", account: Bob);
        var albums = await AlbumsAsync();
        albums.EditName = "Spain";
        albums.EditPlace = "Spain";
        await albums.SaveCommand.ExecuteAsync(null);

        albums.EditName = "Bob's";
        albums.EditPlace = string.Empty;
        albums.EditAccount = albums.Accounts.Single(account => account.Id == Bob);
        await albums.SaveCommand.ExecuteAsync(null);

        albums.Albums.Select(album => (album.Name, album.CountText)).ShouldBe([("Bob's", "1 photos")]);
        albums.Photos.Select(photo => photo.Photo.RelativePath).ShouldBe(["bob.jpg"]);
        (albums.EditName, albums.EditAccount?.Id).ShouldBe(("Bob's", Bob));
    }

    [Fact]
    public async Task save_a_search_as_an_album_and_refuse_an_empty_one()
    {
        _ = await SeedAsync("beach/one");
        _ = await SeedAsync("home");
        var albums = await AlbumsAsync();

        await albums.SaveAsAlbumCommand.ExecuteAsync(new Source("Beach", new AlbumRules(Text: "beach"), []));
        var saved = (albums.SelectedAlbum?.Name, string.Join(",", albums.Photos.Select(photo => photo.Photo.RelativePath)));
        await albums.SaveAsAlbumCommand.ExecuteAsync(new Source("Nothing", new AlbumRules(), []));

        saved.ShouldBe(("Beach", "beach/one.jpg"));
        albums.Albums.Count.ShouldBe(1);
        albums.MessageText.ShouldBe("There is nothing to save: set a filter or pick photos first.");
    }

    [Fact]
    public async Task save_timeline_picks_as_an_album_and_leave_a_photo_out()
    {
        var one = await SeedAsync("one");
        var two = await SeedAsync("two");
        var albums = await AlbumsAsync();
        await albums.SaveAsAlbumCommand.ExecuteAsync(new Source("Picks", new AlbumRules(), [one.ItemId, two.ItemId]));

        albums.SelectedPhoto = albums.Photos.Single(photo => photo.ItemId == one.ItemId);
        await albums.RemovePhotoCommand.ExecuteAsync(null);
        await albums.RefreshCommand.ExecuteAsync(null);

        albums.Albums.Single().CountText.ShouldBe("1 photos");
        albums.Photos.Select(photo => photo.ItemId).ShouldBe([two.ItemId]);
    }

    [Fact]
    public async Task delete_an_album_and_keep_its_photos()
    {
        _ = await SeedAsync("spain", country: "Spain");
        var albums = await AlbumsAsync();
        albums.EditName = "Spain";
        albums.EditPlace = "Spain";
        await albums.SaveCommand.ExecuteAsync(null);

        await albums.DeleteCommand.ExecuteAsync(null);

        albums.Albums.ShouldBeEmpty();
        albums.SelectedAlbum.ShouldBeNull();
        albums.MessageText.ShouldBe("No albums yet. Make one here, or save a search or timeline picks as an album.");
        await using var context = temporary.Database.CreateContext();
        context.Photos.Count().ShouldBe(1);
    }

    [Fact]
    public async Task play_a_slideshow_to_the_last_photo_and_stop()
    {
        _ = await SeedAsync("one", taken: new DateTime(2024, 1, 2));
        _ = await SeedAsync("two", taken: new DateTime(2024, 1, 1));
        var albums = await AlbumsAsync();
        await albums.SaveAsAlbumCommand.ExecuteAsync(new Source("All", new AlbumRules(Text: ".jpg"), []));
        albums.SlideshowClock = time;
        albums.OpenCommand.Execute(albums.Photos[0]);

        albums.ToggleSlideshowCommand.Execute(null);
        var running = albums.IsSlideshowRunning;
        time.Advance(PhotoListViewModel.SlideshowInterval);
        await WaitForAsync(() => albums.ViewedPhoto == albums.Photos[1]);
        time.Advance(PhotoListViewModel.SlideshowInterval);
        await albums.Slideshow;

        running.ShouldBeTrue();
        albums.ViewedPhoto.ShouldBe(albums.Photos[1]);
        albums.IsSlideshowRunning.ShouldBeFalse();
    }

    [Fact]
    public async Task export_the_open_album_to_the_folder_picked_and_list_what_it_skipped()
    {
        var kept = await SeedAsync("one");
        _ = await SeedAsync("two");
        var source = Path.Combine(Path.GetDirectoryName(temporary.Database.Path)!, "one.jpg");
        await File.WriteAllBytesAsync(source, await File.ReadAllBytesAsync(PhotoIndex.PhotoMetadataReaderShould.Fixture("full-exif.jpg"), Token), Token);
        await using (var context = temporary.Database.CreateContext())
        {
            context.Photos.Single(photo => photo.ItemId == kept.ItemId).LocalPath = source;
            _ = await context.SaveChangesAsync(Token);
        }

        var albums = await AlbumsAsync();
        albums.ProgressFactory = report => new Reporter(report);
        await albums.SaveAsAlbumCommand.ExecuteAsync(new Source("Both", new AlbumRules(Text: ".jpg"), []));
        albums.ExportZip = true;
        folders.Folder = Path.Combine(Path.GetDirectoryName(temporary.Database.Path)!, "exported");

        await albums.ExportCommand.ExecuteAsync(null);

        albums.ExportText.ShouldStartWith("Exported 1 files (");
        albums.ExportText.ShouldEndWith("; 1 skipped.");
        albums.ExportSkipped.ShouldBe(["two.jpg: The file is not on this computer."]);
        File.Exists(Path.Combine(folders.Folder, "Both.zip")).ShouldBeTrue();
        albums.IsExporting.ShouldBeFalse();
    }

    [Fact]
    public async Task not_export_without_an_album_or_a_folder()
    {
        _ = await SeedAsync("one");
        var albums = await AlbumsAsync();

        await albums.ExportCommand.ExecuteAsync(null);
        var withoutAlbum = albums.ExportText;
        await albums.SaveAsAlbumCommand.ExecuteAsync(new Source("One", new AlbumRules(Text: "one"), []));
        await albums.ExportCommand.ExecuteAsync(null);

        withoutAlbum.ShouldBe("Open an album with photos first.");
        albums.ExportText.ShouldBeEmpty();
    }

    public void Dispose() => temporary.Dispose();

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 200 && !condition(); attempt++) await Task.Delay(10, Token);
    }

    private async Task<AlbumsViewModel> AlbumsAsync()
    {
        var database = await temporary.MigratedAsync();
        var thumbnails = new ThumbnailCache(Path.Combine(Path.GetDirectoryName(database.Path)!, "thumbs"), long.MaxValue, TimeProvider.System);
        var albums = new AlbumsViewModel(new AlbumStore(database, time), new PhotoExporter(English), folders, new PhotoMarkStore(database), thumbnails, new NoFolders(), English, CultureInfo.GetCultureInfo("en-GB"),
            _ => new FakeImage(), action => action());
        await albums.RefreshCommand.ExecuteAsync(null);

        return albums;
    }

    private async Task<Photo> SeedAsync(string name, Guid? account = null, string? country = null, DateTime? taken = null)
    {
        var database = await temporary.MigratedAsync();
        var photo = new Photo
        {
            ItemId = Guid.NewGuid(), AccountId = account ?? Ada, AccountName = account == Bob ? "Bob" : "Ada", RelativePath = $"{name}.jpg",
            DateTaken = taken ?? new DateTime(2024, 7, 14, 12, 0, 0), DateTakenEstimated = false, Country = country, MetadataState = ProcessingState.Done
        };
        await using var context = database.CreateContext();
        _ = context.Photos.Add(photo);
        _ = await context.SaveChangesAsync(Token);

        return photo;
    }

    private sealed record Source(string AlbumName, AlbumRules AlbumRules, IReadOnlyList<Guid> AlbumItems) : IAlbumSource;

    private sealed class Folders : IFolderPicker
    {
        public string? Folder { get; set; }

        public Task<string?> PickFolderAsync(string title, CancellationToken cancellationToken) => Task.FromResult(Folder);
    }

    private sealed class Reporter(Action<ExportProgress> report) : IProgress<ExportProgress>
    {
        public void Report(ExportProgress value) => report(value);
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
