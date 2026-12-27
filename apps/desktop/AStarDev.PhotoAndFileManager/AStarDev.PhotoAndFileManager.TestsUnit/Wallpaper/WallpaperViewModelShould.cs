using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Application;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.Memories;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Photos;
using AStarDev.PhotoAndFileManager.Schedule;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using AStarDev.PhotoAndFileManager.Wallpaper;
using Avalonia;
using Avalonia.Media;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Wallpaper;

public sealed class WallpaperViewModelShould : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);
    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly FakeTimeProvider time = new(Now);
    private readonly FakeProcessRunner runner = new();

    public WallpaperViewModelShould() => time.SetLocalTimeZone(TimeZoneInfo.Utc);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task load_the_saved_settings_and_the_current_wallpaper()
    {
        var landscape = await SeedAsync("landscape");
        _ = await Changer("KDE").SaveSettingsAsync(new WallpaperSettings(true, 45, 7), Token);
        _ = await Changer("KDE").NextAsync(Token);

        var wallpaper = await LoadedAsync("KDE");

        (wallpaper.IsEnabled, wallpaper.IntervalMinutes).ShouldBe((true, 45m));
        wallpaper.CurrentPhoto?.ItemId.ShouldBe(landscape.ItemId);
        wallpaper.MessageText.ShouldBeEmpty();
    }

    [Fact]
    public async Task change_the_wallpaper_now_and_show_me_the_photo_in_the_viewer()
    {
        var landscape = await SeedAsync("landscape");
        var wallpaper = await LoadedAsync("KDE");

        await wallpaper.ChangeNowCommand.ExecuteAsync(null);
        wallpaper.ShowPhotoCommand.Execute(null);

        wallpaper.CurrentPhoto?.ItemId.ShouldBe(landscape.ItemId);
        wallpaper.ViewedPhoto.ShouldBeSameAs(wallpaper.CurrentPhoto);
        runner.Runs.Count.ShouldBe(2);
    }

    [Fact]
    public async Task say_why_it_cannot_change_the_wallpaper_on_another_desktop()
    {
        _ = await SeedAsync("landscape");
        var wallpaper = await LoadedAsync("XFCE");

        await wallpaper.ChangeNowCommand.ExecuteAsync(null);

        wallpaper.MessageText.ShouldBe("The wallpaper can only be set on GNOME, Cinnamon or KDE Plasma; XDG_CURRENT_DESKTOP is \"XFCE\".");
        wallpaper.ShowPhotoCommand.CanExecute(null).ShouldBeFalse();
    }

    [Fact]
    public async Task show_the_folders_that_hold_photos_as_a_tree_with_their_counts()
    {
        _ = await SeedAsync("may", Path.Combine("Private", "2019"));
        _ = await SeedAsync("june", Path.Combine("Private", "2019"));
        _ = await SeedAsync("beach", "Holidays");

        var wallpaper = await LoadedAsync("KDE");

        var top = wallpaper.Folders.ShouldHaveSingleItem();
        (top.Folder, top.Count).ShouldBe((Root(), 3));
        top.Children.Select(child => (child.Name, child.Count)).ShouldBe([("Holidays", 1), ("Private", 2)]);
    }

    [Fact]
    public async Task save_the_folders_i_tick_and_untick_and_tick_them_again_next_time()
    {
        _ = await SeedAsync("may", Path.Combine("Private", "2019"));
        _ = await SeedAsync("beach", "Holidays");
        _ = await SeedAsync("work", "Work");
        var wallpaper = await LoadedAsync("KDE");
        var (holidays, privateFolder, work) = (Folder(wallpaper, "Holidays"), Folder(wallpaper, "Private"), Folder(wallpaper, "Work"));

        privateFolder.IsChecked = true;
        work.IsChecked = true;
        holidays.IsChecked = true;
        holidays.IsChecked = false;
        await wallpaper.Saving;

        wallpaper.ExcludedFolders.ShouldBe([privateFolder.Folder, work.Folder]);
        privateFolder.Children.ShouldHaveSingleItem().IsChecked.ShouldBeTrue();
        var reloaded = await LoadedAsync("KDE");
        reloaded.Folders.Single().SelfAndBelow().Where(node => node.IsExcluded).Select(node => node.Name).ShouldBe(["Private", "Work"]);
        await reloaded.RemoveExcludedFolderCommand.ExecuteAsync(work.Folder);
        Folder(reloaded, "Work").IsChecked.ShouldBeFalse();
        reloaded.ExcludedFolders.ShouldBe([privateFolder.Folder]);
    }

    [Fact]
    public async Task say_when_no_photo_fits()
    {
        var wallpaper = await LoadedAsync("KDE");

        await wallpaper.ChangeNowCommand.ExecuteAsync(null);

        wallpaper.MessageText.ShouldBe("No photo fits as wallpaper: it takes a landscape photo of at least 1920 × 1080 pixels that has not been wallpaper lately.");
    }

    [Fact]
    public async Task save_switching_on_and_the_interval()
    {
        var wallpaper = await LoadedAsync("KDE");

        wallpaper.IsEnabled = true;
        wallpaper.IntervalMinutes = 15;
        await wallpaper.Saving;

        (await Changer("KDE").SettingsAsync(Token)).ShouldBeOfType<Ok<WallpaperSettings, string>>().Value.ShouldBe(new WallpaperSettings(true, 15, 7));
    }

    [Fact]
    public async Task remember_the_largest_screen()
    {
        _ = await SeedAsync("landscape");
        var wallpaper = await LoadedAsync("GNOME");

        await wallpaper.RememberScreenAsync([new PixelSize(1920, 1080), new PixelSize(3840, 2160)], Token);
        await wallpaper.ChangeNowCommand.ExecuteAsync(null);

        wallpaper.MessageText.ShouldContain("3840 × 2160");
    }

    [Fact]
    public async Task change_the_wallpaper_every_interval_while_switched_on()
    {
        _ = await SeedAsync("landscape");
        _ = await Changer("KDE").SaveSettingsAsync(new WallpaperSettings(true, 30, 7), Token);
        var wallpaper = await LoadedAsync("KDE");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var running = wallpaper.RunAsync(stop.Token);

        time.Advance(TimeSpan.FromMinutes(29));
        await Task.Delay(100, Token);
        var early = runner.Runs.Count;
        time.Advance(TimeSpan.FromMinutes(1));
        for (var attempt = 0; attempt < 500 && runner.Runs.Count < 2; attempt++) await Task.Delay(10, Token);
        await stop.CancelAsync();
        await running;

        early.ShouldBe(0);
        runner.Runs.Count.ShouldBe(2);
    }

    [Fact]
    public async Task leave_the_wallpaper_alone_while_switched_off()
    {
        _ = await SeedAsync("landscape");
        var wallpaper = await LoadedAsync("KDE");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var running = wallpaper.RunAsync(stop.Token);

        time.Advance(TimeSpan.FromMinutes(31));
        await Task.Delay(100, Token);
        await stop.CancelAsync();
        await running;

        runner.Runs.ShouldBeEmpty();
    }

    public void Dispose() => temporary.Dispose();

    // A unit folder beside the temporary photo index and a fake systemctl, so no test installs a timer on this machine.
    private ScheduleInstaller Installer()
        => new(runner, Path.Combine(Path.GetDirectoryName(temporary.Database.Path)!, "systemd-user"), ["/opt/astardev/AStarDev.PhotoAndFileManager"], null, NullLogger<ScheduleInstaller>.Instance);

    [Fact]
    public async Task show_a_photo_for_each_plasma_screen_and_save_the_repeat_window()
    {
        _ = await SeedAsync("first");
        _ = await SeedAsync("second");
        runner.PlasmaScreens = "[[0,1920,1080],[1,1920,1080]]";
        var wallpaper = await LoadedAsync("KDE");

        await wallpaper.ChangeNowCommand.ExecuteAsync(null);
        wallpaper.RepeatDays = 3;
        await wallpaper.Saving;

        wallpaper.CurrentPhotos.Count.ShouldBe(2);
        wallpaper.CurrentPhoto.ShouldBeSameAs(wallpaper.CurrentPhotos[0]);
        (await Changer("KDE").SettingsAsync(Token)).ShouldBeOfType<Ok<WallpaperSettings, string>>().Value.RepeatDays.ShouldBe(3);
    }

    private WallpaperChanger Changer(string currentDesktop)
        => new(temporary.Database, new MemoryPicker(temporary.Database, time, new Random(7)), runner, time, currentDesktop, NullLogger<WallpaperChanger>.Instance);

    private async Task<WallpaperViewModel> LoadedAsync(string currentDesktop)
    {
        _ = await temporary.MigratedAsync();
        var thumbnails = new ThumbnailCache(Path.Combine(Path.GetDirectoryName(temporary.Database.Path)!, "thumbs"), long.MaxValue, TimeProvider.System);
        var wallpaper = new WallpaperViewModel(
            Changer(currentDesktop), Installer(), time, new PhotoMarkStore(temporary.Database), thumbnails, new NoFolders(), English, CultureInfo.GetCultureInfo("en-GB"), _ => new FakeImage(),
            action => action());
        await wallpaper.LoadCommand.ExecuteAsync(null);

        return wallpaper;
    }

    private string Root() => Path.Combine(Path.GetDirectoryName(temporary.Database.Path)!, "photos");

    private static FolderNode Folder(WallpaperViewModel wallpaper, string name) => wallpaper.Folders.Single().Children.Single(child => child.Name == name);

    private async Task<Photo> SeedAsync(string name, string? subfolder = null)
    {
        _ = await temporary.MigratedAsync();
        var folder = Directory.CreateDirectory(subfolder is null ? Root() : Path.Combine(Root(), subfolder)).FullName;
        using var scene = SyntheticPhotos.Scene(1, 2000, 1200);
        var photo = new Photo
        {
            ItemId = Guid.NewGuid(), AccountId = Guid.NewGuid(), AccountName = "ada", RelativePath = $"{name}.jpg", LocalPath = SyntheticPhotos.Save(Path.Combine(folder, $"{name}.jpg"), SyntheticPhotos.Jpeg(scene, 85)),
            Size = 1_000, LocalHash = name, DateTaken = new DateTime(2015, 3, 1), DateTakenEstimated = false, Width = 2000, Height = 1200, MetadataState = ProcessingState.Done
        };
        await using var context = temporary.Database.CreateContext();
        _ = context.Photos.Add(photo);
        _ = await context.SaveChangesAsync(Token);

        return photo;
    }

    private sealed class NoFolders : IFolderOpener
    {
        public Result<Unit, string> Open(string folder) => Unit.Instance;
    }

    private sealed class FakeImage : IImage
    {
        public Size Size => new(1, 1);

        public void Draw(DrawingContext context, Rect sourceRect, Rect destRect)
        {
        }
    }
}
