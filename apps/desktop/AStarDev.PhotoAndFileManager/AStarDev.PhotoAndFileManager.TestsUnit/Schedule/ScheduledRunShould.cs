using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.Memories;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Schedule;
using AStarDev.PhotoAndFileManager.TestsUnit.Memories;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.Wallpaper;
using AStarDev.PhotoAndFileManager.Wallpaper;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Schedule;

public sealed class ScheduledRunShould : IDisposable
{
    private static readonly DateTimeOffset NineAm = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);
    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly FakeTimeProvider time = new(NineAm);
    private readonly FakeProcessRunner runner = new();
    private readonly FakeDesktopNotifier desktop = new();
    private int opened;

    public ScheduledRunShould() => time.SetLocalTimeZone(TimeZoneInfo.Utc);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void know_the_verbs()
        => (ScheduledRun.Parse(["wallpaper", "next"]), ScheduledRun.Parse(["memories", "notify"])).ShouldBe((Option.Some(ScheduledJob.Wallpaper), Option.Some(ScheduledJob.Memories)));

    [Theory]
    [InlineData("")]
    [InlineData("--show memories")]
    [InlineData("wallpaper")]
    [InlineData("wallpaper next now")]
    public void start_the_app_for_anything_else(string commandLine)
        => ScheduledRun.Parse(commandLine.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ShouldBe(Option.None<ScheduledJob>());

    [Theory]
    [InlineData("GNOME", "wayland-0", null, "unix:path=/run/user/1000/bus", true)]
    [InlineData("X-Cinnamon", null, ":0", "unix:path=/run/user/1000/bus", true)]
    [InlineData(null, "wayland-0", ":0", "unix:path=/run/user/1000/bus", false)]
    [InlineData("GNOME", null, "", "unix:path=/run/user/1000/bus", false)]
    [InlineData("GNOME", "wayland-0", ":0", null, false)]
    public void wait_for_the_desktop_session_to_share_its_desktop_display_and_bus(string? desktop, string? wayland, string? display, string? bus, bool ready)
    {
        var environment = new Dictionary<string, string?> { ["XDG_CURRENT_DESKTOP"] = desktop, ["WAYLAND_DISPLAY"] = wayland, ["DISPLAY"] = display, ["DBUS_SESSION_BUS_ADDRESS"] = bus };

        ScheduledRun.SessionReady(name => environment.GetValueOrDefault(name)).ShouldBe(ready);
    }

    [Fact]
    public async Task exit_75_so_systemd_retries_before_the_desktop_session_is_ready()
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();

        (await ScheduledRun.RunAsync(ScheduledJob.Wallpaper, _ => null, services, Token)).ShouldBe(75);
    }

    [Fact]
    public async Task change_the_wallpaper_once_the_interval_has_passed_and_skip_it_until_then()
    {
        _ = await SeedAsync("landscape", 2000, 1200, new DateTime(2015, 3, 1));
        _ = await Changer().SaveSettingsAsync(new WallpaperSettings(true, 30, 7), Token);

        var first = await ScheduledRun.WallpaperAsync(Changer(), NullLogger.Instance, Token);
        var changes = runner.Runs.Count;
        time.Advance(TimeSpan.FromMinutes(15));
        var early = await ScheduledRun.WallpaperAsync(Changer(), NullLogger.Instance, Token);
        var skipped = runner.Runs.Count;

        (first, early).ShouldBe((0, 0));
        (changes, skipped).ShouldBe((2, 2));
    }

    [Fact]
    public async Task leave_the_wallpaper_alone_while_the_rotation_is_switched_off()
    {
        _ = await SeedAsync("landscape", 2000, 1200, new DateTime(2015, 3, 1));

        (await ScheduledRun.WallpaperAsync(Changer(), NullLogger.Instance, Token)).ShouldBe(0);

        runner.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task exit_1_when_the_wallpaper_could_not_be_set()
    {
        _ = await SeedAsync("landscape", 2000, 1200, new DateTime(2015, 3, 1));
        _ = await Changer().SaveSettingsAsync(new WallpaperSettings(true, 30, 7), Token);
        runner.FailWith = "qdbus-qt6 exited with code 1: Service not found";

        (await ScheduledRun.WallpaperAsync(Changer(), NullLogger.Instance, Token)).ShouldBe(1);
    }

    [Fact]
    public async Task open_the_photo_manager_on_the_memories_when_the_notification_is_clicked()
    {
        _ = await SeedAsync("last-year", 1600, 1200, NineAm.Date.AddYears(-1));
        desktop.Click = true;

        (await ScheduledRun.MemoriesAsync(Notifier(), Open, NullLogger.Instance, Token)).ShouldBe(0);

        (desktop.Shown.Count, opened).ShouldBe((1, 1));
    }

    [Fact]
    public async Task exit_without_opening_anything_when_the_notification_is_not_clicked_or_already_shown_today()
    {
        _ = await SeedAsync("last-year", 1600, 1200, NineAm.Date.AddYears(-1));

        var shown = await ScheduledRun.MemoriesAsync(Notifier(), Open, NullLogger.Instance, Token);
        var again = await ScheduledRun.MemoriesAsync(Notifier(), Open, NullLogger.Instance, Token);

        (shown, again, desktop.Shown.Count, opened).ShouldBe((0, 0, 1, 0));
    }

    [Fact]
    public async Task exit_1_when_the_memories_could_not_be_opened()
    {
        _ = await SeedAsync("last-year", 1600, 1200, NineAm.Date.AddYears(-1));
        desktop.Click = true;

        (await ScheduledRun.MemoriesAsync(Notifier(), () => "No such file", NullLogger.Instance, Token)).ShouldBe(1);
    }

    [Fact]
    public async Task exit_1_when_the_notification_could_not_be_shown()
    {
        _ = await SeedAsync("last-year", 1600, 1200, NineAm.Date.AddYears(-1));
        desktop.FailWith = "notify-send exited with code 1";

        (await ScheduledRun.MemoriesAsync(Notifier(), Open, NullLogger.Instance, Token)).ShouldBe(1);
        opened.ShouldBe(0);
    }

    public void Dispose() => temporary.Dispose();

    private Result<Unit, string> Open()
    {
        opened++;

        return Unit.Instance;
    }

    private WallpaperChanger Changer()
        => new(temporary.Database, new MemoryPicker(temporary.Database, time, new Random(7)), runner, time, "KDE", NullLogger<WallpaperChanger>.Instance);

    private MemoriesNotifier Notifier()
        => new(temporary.Database, new MemoryPicker(temporary.Database, time, new Random(7)), desktop, English, time, NullLogger<MemoriesNotifier>.Instance);

    private async Task<Photo> SeedAsync(string name, int width, int height, DateTime taken)
    {
        _ = await temporary.MigratedAsync();
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(temporary.Database.Path)!, "photos")).FullName;
        using var scene = SyntheticPhotos.Scene(1, width, height);
        var photo = new Photo
        {
            ItemId = Guid.NewGuid(), AccountId = Guid.NewGuid(), AccountName = "ada", RelativePath = $"{name}.jpg", LocalPath = SyntheticPhotos.Save(Path.Combine(folder, $"{name}.jpg"), SyntheticPhotos.Jpeg(scene, 85)),
            Size = 1_000, LocalHash = name, DateTaken = taken, DateTakenEstimated = false, Width = width, Height = height, MetadataState = ProcessingState.Done
        };
        await using var context = temporary.Database.CreateContext();
        _ = context.Photos.Add(photo);
        _ = await context.SaveChangesAsync(Token);

        return photo;
    }
}
