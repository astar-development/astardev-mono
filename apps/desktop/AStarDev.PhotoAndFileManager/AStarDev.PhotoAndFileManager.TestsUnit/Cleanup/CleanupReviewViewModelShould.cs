using System.Globalization;
using AStarDev.PhotoAndFileManager.Application;
using AStarDev.PhotoAndFileManager.Cleanup;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Photos;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Avalonia;
using Avalonia.Media;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Cleanup;

public sealed class CleanupReviewViewModelShould : IDisposable
{
    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly RecordingSaveFilePicker picker = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task list_screenshots_largest_first_with_why_each_is_one()
    {
        _ = await SeedAsync("/p/Screenshot_1.png", 300, photo => photo.ScreenshotRule = ScreenshotRule.Name);
        _ = await SeedAsync("/p/Screenshots/a.png", 900, photo => photo.ScreenshotRule = ScreenshotRule.Folder);
        _ = await SeedAsync("/p/beach.jpg", 5_000);

        var review = await ReviewAsync();

        review.Items.Select(item => (item.Path, item.Reason)).ShouldBe([("/p/Screenshots/a.png", "In a screenshots folder"), ("/p/Screenshot_1.png", "Screenshot by its name")]);
        review.TotalsText.ShouldBe("Files: 2 · Space: 1.2 KB");
    }

    [Fact]
    public async Task list_blurry_and_badly_exposed_shots_under_thresholds_the_user_adjusts()
    {
        _ = await SeedAsync("/p/soft.jpg", 100, Quality(sharpness: 50));
        _ = await SeedAsync("/p/blur.jpg", 200, Quality(sharpness: 10));
        _ = await SeedAsync("/p/pocket.jpg", 300, Quality(sharpness: 500, dark: 0.97f));
        _ = await SeedAsync("/p/flash.jpg", 400, Quality(sharpness: 500, bright: 0.95f));
        _ = await SeedAsync("/p/sharp.jpg", 500, Quality(sharpness: 500));
        var review = await ReviewAsync();

        review.SelectedKind = review.Kinds.Single(kind => kind.Kind == CleanupKind.Blurry);
        await review.RefreshCommand.ExecuteAsync(null);
        var standard = review.Items.Select(item => (item.Path, item.Reason)).ToList();
        review.SharpnessBelow = 60;
        review.ExposurePercent = 96;
        await review.RefreshCommand.ExecuteAsync(null);

        standard.ShouldBe([("/p/flash.jpg", "Nearly all white"), ("/p/pocket.jpg", "Nearly all black"), ("/p/blur.jpg", "Blurry")]);
        review.Items.Select(item => item.Path).ShouldBe(["/p/pocket.jpg", "/p/blur.jpg", "/p/soft.jpg"]);
    }

    [Fact]
    public async Task list_videos_large_in_size_or_in_bytes_per_minute_with_their_length()
    {
        _ = await SeedAsync("/v/long.mp4", 600_000_000, Video(seconds: 3_600));
        _ = await SeedAsync("/v/dense.mov", 200_000_000, Video(seconds: 30));
        _ = await SeedAsync("/v/small.mp4", 50_000_000, Video(seconds: 60));
        var review = await ReviewAsync();

        review.SelectedKind = review.Kinds.Single(kind => kind.Kind == CleanupKind.LargeVideos);
        await review.RefreshCommand.ExecuteAsync(null);

        review.Items.Select(item => (item.Path, item.Reason, item.Details)).ShouldBe([
            ("/v/long.mp4", "Large video", "600 MB · 1,920 × 1,080 · 1:00:00"),
            ("/v/dense.mov", "Large for its length", "200 MB · 1,920 × 1,080 · 0:30")
        ]);
        review.TotalsText.ShouldBe("Files: 2 · Space: 800 MB");
    }

    [Fact]
    public async Task keep_ticked_files_off_every_tab_for_good()
    {
        _ = await SeedAsync("/p/Screenshot_1.png", 300, photo => photo.ScreenshotRule = ScreenshotRule.Name);
        _ = await SeedAsync("/p/Screenshot_2.png", 200, photo => photo.ScreenshotRule = ScreenshotRule.Name);
        var review = await ReviewAsync();

        review.Items[0].IsSelected = true;
        await review.KeepSelectedCommand.ExecuteAsync(null);

        review.Items.Select(item => item.Path).ShouldBe(["/p/Screenshot_2.png"]);
        review.TotalsText.ShouldBe("Files: 1 · Space: 200 B");
        (await ReviewAsync()).Items.Select(item => item.Path).ShouldBe(["/p/Screenshot_2.png"]);
    }

    [Fact]
    public async Task put_ticked_files_on_the_removal_list_and_take_them_off_again()
    {
        _ = await SeedAsync("/p/Screenshot_1.png", 300, photo => photo.ScreenshotRule = ScreenshotRule.Name);
        _ = await SeedAsync("/p/Screenshot_2.png", 200, photo => photo.ScreenshotRule = ScreenshotRule.Name);
        var review = await ReviewAsync();

        review.SelectAllCommand.Execute(null);
        await review.ListSelectedCommand.ExecuteAsync(null);
        var listed = review.Items.Select(item => (item.Listed, item.IsSelected)).ToList();
        review.Items[1].IsSelected = true;
        await review.UnlistSelectedCommand.ExecuteAsync(null);

        listed.ShouldBe([(true, false), (true, false)]);
        (await ReviewAsync()).Items.Select(item => item.Listed).ShouldBe([true, false]);
    }

    [Fact]
    public async Task export_every_listed_file_from_every_tab_in_the_duplicate_lists_format()
    {
        var screenshot = await SeedAsync("/p/Screenshot_1.png", 300, photo => photo.ScreenshotRule = ScreenshotRule.Name);
        var video = await SeedAsync("/v/long.mp4", 600_000_000, Video(seconds: 3_600));
        _ = await SeedAsync("/p/Screenshot_2.png", 200, photo => photo.ScreenshotRule = ScreenshotRule.Name);
        var path = Path.Combine(Path.GetDirectoryName((await temporary.MigratedAsync()).Path)!, "clean-up.csv");
        picker.Chosen = path;
        var review = await ReviewAsync();
        _ = await new CleanupReview(await temporary.MigratedAsync()).ListAsync([screenshot.ItemId, video.ItemId], true, Token);

        await review.PrepareExportCommand.ExecuteAsync(null);
        var prepared = review.ExportText;
        await review.SaveExportCommand.ExecuteAsync(null);

        prepared.ShouldBe("Files to remove: 2 · Space freed: 600 MB. Nothing is moved or deleted; the list only names them.");
        picker.Asked.ShouldBe([("Save the clean-up removal list", "clean-up-removal-list.csv")]);
        (await File.ReadAllTextAsync(path, Token)).ShouldBe(
            "Path,Account,Size,SetType,KeeperPath,Reason\r\n/v/long.mp4,Ada,600000000,LargeVideos,,LargeVideo\r\n/p/Screenshot_1.png,Ada,300,Screenshots,,ScreenshotName\r\n");
        (review.ExportReady, review.ExportText).ShouldBe((false, $"Removal list saved to {path}"));
    }

    [Fact]
    public async Task say_when_a_tab_has_nothing_to_clean_up()
        => (await ReviewAsync()).MessageText.ShouldBe("Nothing to clean up here.");

    public void Dispose() => temporary.Dispose();

    private static Action<Photo> Quality(double sharpness, float dark = 0, float bright = 0)
        => photo => (photo.QualityState, photo.Sharpness, photo.DarkShare, photo.BrightShare) = (ProcessingState.Done, sharpness, dark, bright);

    private static Action<Photo> Video(double seconds)
        => photo => (photo.IsVideo, photo.DurationSeconds, photo.Width, photo.Height) = (true, seconds, 1920, 1080);

    private async Task<CleanupReviewViewModel> ReviewAsync()
    {
        var database = await temporary.MigratedAsync();
        var thumbnails = new ThumbnailCache(Path.Combine(Path.GetDirectoryName(database.Path)!, "thumbs"), long.MaxValue, TimeProvider.System);
        var review = new CleanupReviewViewModel(new CleanupReview(database), thumbnails, English, CultureInfo.GetCultureInfo("en-GB"), _ => new FakeImage(), action => action(), picker);
        await review.RefreshCommand.ExecuteAsync(null);

        return review;
    }

    private async Task<Photo> SeedAsync(string localPath, long size, Action<Photo>? change = null)
    {
        var database = await temporary.MigratedAsync();
        var photo = new Photo { ItemId = Guid.NewGuid(), AccountName = "Ada", RelativePath = Path.GetFileName(localPath), LocalPath = localPath, Size = size };
        change?.Invoke(photo);
        await using var context = database.CreateContext();
        _ = context.Photos.Add(photo);
        _ = await context.SaveChangesAsync(Token);

        return photo;
    }

    private sealed class RecordingSaveFilePicker : ISaveFilePicker
    {
        public List<(string Title, string SuggestedName)> Asked { get; } = [];

        public string? Chosen { get; set; }

        public Task<string?> PickSaveFileAsync(string title, string suggestedName, CancellationToken cancellationToken)
        {
            Asked.Add((title, suggestedName));

            return Task.FromResult(Chosen);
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
