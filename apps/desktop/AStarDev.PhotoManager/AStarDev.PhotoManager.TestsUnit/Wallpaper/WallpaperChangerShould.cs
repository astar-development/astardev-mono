using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.Memories;
using AStarDev.PhotoManager.PhotoIndex;
using AStarDev.PhotoManager.TestsUnit.PhotoIndex;
using AStarDev.PhotoManager.Wallpaper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using SkiaSharp;

namespace AStarDev.PhotoManager.TestsUnit.Wallpaper;

public sealed class WallpaperChangerShould : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly FakeTimeProvider time = new(Now);
    private readonly FakeProcessRunner runner = new();

    public WallpaperChangerShould() => time.SetLocalTimeZone(TimeZoneInfo.Utc);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task set_an_upright_copy_of_a_landscape_photo_at_least_the_screen_size_through_gsettings_on_gnome()
    {
        _ = await SeedAsync("portrait", 2000, 3000);
        _ = await SeedAsync("too-small", 1600, 1200);
        var sideways = await SeedAsync("sideways", 1200, 2000, orientation: 6);
        var changer = Changer("ubuntu:GNOME");

        var changed = (await changer.NextAsync(Token)).ShouldBeOfType<Ok<Photo, WallpaperError>>().Value;

        changed.ItemId.ShouldBe(sideways.ItemId);
        var uri = Wallpapers().Single().Uri;
        runner.Runs.Select(run => (run.Program, string.Join(' ', run.Arguments))).ShouldBe(
        [
            ("gsettings", $"set org.gnome.desktop.background picture-uri {uri}"),
            ("gsettings", $"set org.gnome.desktop.background picture-uri-dark {uri}")
        ]);
        using var copy = SKBitmap.Decode(new Uri(uri).LocalPath);
        (copy.Width, copy.Height).ShouldBe((1920, 1152));
    }

    [Fact]
    public async Task set_the_picture_uri_on_cinnamon()
    {
        _ = await SeedAsync("landscape", 2000, 1200);

        (await Changer("X-Cinnamon").NextAsync(Token)).ShouldBeOfType<Ok<Photo, WallpaperError>>();

        runner.Runs.Select(run => (run.Program, string.Join(' ', run.Arguments))).ShouldBe([("gsettings", $"set org.cinnamon.desktop.background picture-uri {Wallpapers().Single().Uri}")]);
    }

    [Fact]
    public async Task set_the_picture_file_on_plasma()
    {
        _ = await SeedAsync("landscape", 2000, 1200);

        (await Changer("KDE").NextAsync(Token)).ShouldBeOfType<Ok<Photo, WallpaperError>>();

        runner.Runs.Select(run => (run.Program, string.Join(' ', run.Arguments))).ShouldBe(
            [("plasma-apply-wallpaperimage", $"--fill-mode preserveAspectCrop {new Uri(Wallpapers().Single().Uri).LocalPath}")]);
    }

    [Fact]
    public async Task never_pick_a_photo_in_an_excluded_folder_or_below_it()
    {
        var root = Path.GetDirectoryName(temporary.Database.Path)!;
        _ = await SeedAsync("private", 2000, 1200, subfolder: Path.Combine("Private", "2019"));
        var sibling = await SeedAsync("sibling", 2000, 1200, subfolder: "Private Holidays");
        var changer = Changer("GNOME");
        (await changer.SaveExcludedFoldersAsync([Path.Combine(root, "Private") + "/"], Token)).ShouldBeOfType<Ok<IReadOnlyList<string>, string>>();

        (await changer.NextAsync(Token)).ShouldBeOfType<Ok<Photo, WallpaperError>>().Value.ItemId.ShouldBe(sibling.ItemId);
        (await changer.NextAsync(Token)).ShouldBeOfType<Fail<Photo, WallpaperError>>().Error.Problem.ShouldBe(WallpaperProblem.NoPhoto);
    }

    [Fact]
    public async Task keep_the_excluded_folders_without_trailing_slashes_duplicates_or_blanks_sorted()
    {
        _ = await temporary.MigratedAsync();
        var changer = Changer("GNOME");

        (await changer.SaveExcludedFoldersAsync(["/photos/b/", "/photos/a", " ", "/photos/b"], Token)).ShouldBeOfType<Ok<IReadOnlyList<string>, string>>().Value.ShouldBe(["/photos/a", "/photos/b"]);

        (await changer.ExcludedFoldersAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<string>, string>>().Value.ShouldBe(["/photos/a", "/photos/b"]);
    }

    [Fact]
    public async Task run_nothing_and_say_so_on_a_desktop_it_cannot_set()
    {
        _ = await SeedAsync("landscape", 2000, 1200);

        var error = (await Changer("XFCE").NextAsync(Token)).ShouldBeOfType<Fail<Photo, WallpaperError>>().Error;

        error.ShouldBe(new WallpaperError(WallpaperProblem.UnsupportedDesktop, "XFCE"));
        runner.Runs.ShouldBeEmpty();
        Wallpapers().ShouldBeEmpty();
    }

    [Fact]
    public async Task say_no_photo_fits_when_none_is_at_least_the_screen_size_it_last_saw()
    {
        _ = await SeedAsync("landscape", 2000, 1200);
        var changer = Changer("GNOME");
        (await changer.SaveScreenAsync(2560, 1440, Token)).ShouldBeOfType<Ok<Unit, string>>();

        var error = (await changer.NextAsync(Token)).ShouldBeOfType<Fail<Photo, WallpaperError>>().Error;

        error.ShouldBe(new WallpaperError(WallpaperProblem.NoPhoto, "2560 × 1440"));
        runner.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task keep_only_the_current_and_previous_wallpaper_each_under_a_new_name()
    {
        for (var number = 0; number < 3; number++) _ = await SeedAsync($"landscape-{number}", 2000, 1200, seed: number);
        var changer = Changer("GNOME");
        var uris = new List<string>();

        for (var change = 0; change < 3; change++)
        {
            (await changer.NextAsync(Token)).ShouldBeOfType<Ok<Photo, WallpaperError>>();
            uris.Add(runner.Runs[^1].Arguments[3]);
            time.Advance(TimeSpan.FromMinutes(30));
        }

        uris.Distinct().Count().ShouldBe(3);
        Wallpapers().Select(file => file.Uri).ShouldBe([uris[1], uris[2]], ignoreOrder: true);
    }

    [Fact]
    public async Task remember_the_photo_shown_as_wallpaper_and_not_pick_it_again_soon()
    {
        var landscape = await SeedAsync("landscape", 2000, 1200);
        var changer = Changer("GNOME");

        _ = await changer.NextAsync(Token);
        var again = await changer.NextAsync(Token);

        (await changer.CurrentAsync(Token)).ShouldBeOfType<Ok<Option<Photo>, string>>().Value.ShouldBeOfType<Option<Photo>.Some>().Value.ItemId.ShouldBe(landscape.ItemId);
        (await temporary.PhotosAsync()).Single().LastShownUtc.ShouldBe(Now);
        again.ShouldBeOfType<Fail<Photo, WallpaperError>>().Error.Problem.ShouldBe(WallpaperProblem.NoPhoto);
    }

    [Fact]
    public async Task remove_the_copy_and_keep_the_photo_unshown_when_gsettings_fails()
    {
        _ = await SeedAsync("landscape", 2000, 1200);
        runner.FailWith = "gsettings exited with code 1: No such schema";
        var changer = Changer("GNOME");

        var error = (await changer.NextAsync(Token)).ShouldBeOfType<Fail<Photo, WallpaperError>>().Error;

        error.ShouldBe(new WallpaperError(WallpaperProblem.Failed, "gsettings exited with code 1: No such schema"));
        Wallpapers().ShouldBeEmpty();
        (await changer.CurrentAsync(Token)).ShouldBeOfType<Ok<Option<Photo>, string>>().Value.ShouldBe(Option.None<Photo>());
        (await temporary.PhotosAsync()).Single().LastShownUtc.ShouldBeNull();
    }

    [Fact]
    public async Task start_off_every_30_minutes_and_keep_the_settings_saved()
    {
        var changer = Changer("GNOME");

        var defaults = (await changer.SettingsAsync(Token)).ShouldBeOfType<Ok<WallpaperSettings, string>>().Value;
        (await changer.SaveSettingsAsync(new WallpaperSettings(true, 90), Token)).ShouldBeOfType<Ok<WallpaperSettings, string>>();

        defaults.ShouldBe(new WallpaperSettings(false, 30));
        (await Changer("GNOME").SettingsAsync(Token)).ShouldBeOfType<Ok<WallpaperSettings, string>>().Value.ShouldBe(new WallpaperSettings(true, 90));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1441)]
    public async Task refuse_an_interval_outside_a_minute_to_a_day(int minutes)
        => (await Changer("GNOME").SaveSettingsAsync(new WallpaperSettings(true, minutes), Token)).ShouldBeOfType<Fail<WallpaperSettings, string>>();

    [Fact]
    public async Task change_when_due_only_once_the_interval_has_passed_since_any_change_and_the_rotation_is_on()
    {
        _ = await SeedAsync("first", 2000, 1200);
        _ = await SeedAsync("second", 2000, 1200, seed: 2);
        var changer = Changer("GNOME");
        var off = await changer.NextIfDueAsync(Token);
        _ = await changer.SaveSettingsAsync(new WallpaperSettings(true, 30), Token);
        _ = await changer.NextAsync(Token);

        time.Advance(TimeSpan.FromMinutes(28));
        var early = await Changer("GNOME").NextIfDueAsync(Token);
        // A timer may fire a little before the interval has passed since the last change was written.
        time.Advance(TimeSpan.FromSeconds(90));
        var due = await Changer("GNOME").NextIfDueAsync(Token);

        off.ShouldBeOfType<Ok<Option<Photo>, WallpaperError>>().Value.ShouldBe(Option.None<Photo>());
        early.ShouldBeOfType<Ok<Option<Photo>, WallpaperError>>().Value.ShouldBe(Option.None<Photo>());
        due.ShouldBeOfType<Ok<Option<Photo>, WallpaperError>>().Value.ShouldBeOfType<Option<Photo>.Some>();
        runner.Runs.Count.ShouldBe(4);
    }

    public void Dispose() => temporary.Dispose();

    private WallpaperChanger Changer(string currentDesktop)
        => new(temporary.Database, new MemoryPicker(temporary.Database, time, new Random(7)), runner, time, currentDesktop, NullLogger<WallpaperChanger>.Instance);

    private List<(string Path, string Uri)> Wallpapers()
    {
        var folder = Path.Combine(Path.GetDirectoryName(temporary.Database.Path)!, "wallpaper");

        return Directory.Exists(folder) ? [.. Directory.EnumerateFiles(folder).Select(file => (file, new Uri(file).AbsoluteUri))] : [];
    }

    // Width and height as stored, before the EXIF orientation; the file is drawn at that size. Taken years ago, so the photo counts as forgotten.
    private async Task<Photo> SeedAsync(string name, int width, int height, int? orientation = null, int seed = 1, string subfolder = "photos")
    {
        _ = await temporary.MigratedAsync();
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(temporary.Database.Path)!, subfolder)).FullName;
        using var scene = SyntheticPhotos.Scene(seed, width, height);
        var localPath = SyntheticPhotos.Save(Path.Combine(folder, $"{name}.jpg"), SyntheticPhotos.Jpeg(scene, 85));
        var photo = new Photo
        {
            ItemId = Guid.NewGuid(), AccountId = Guid.NewGuid(), AccountName = "ada", RelativePath = $"{name}.jpg", LocalPath = localPath, Size = 1_000,
            LocalHash = name, DateTaken = new DateTime(2015, 3, 1), DateTakenEstimated = false, Width = width, Height = height, Orientation = orientation, Categories = ["Photo"],
            MetadataState = ProcessingState.Done
        };
        await using var context = temporary.Database.CreateContext();
        _ = context.Photos.Add(photo);
        _ = await context.SaveChangesAsync(Token);

        return photo;
    }
}
