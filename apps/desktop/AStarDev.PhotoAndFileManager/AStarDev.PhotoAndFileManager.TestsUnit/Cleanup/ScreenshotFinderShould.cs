using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Cleanup;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Tags;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Cleanup;

public sealed class ScreenshotFinderShould : IDisposable
{
    private static readonly DateTimeOffset Modified = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryPhotoDatabase temporary = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task record_the_rule_that_found_each_screenshot_and_check_each_photo_once()
    {
        var named = await SeedAsync("Pictures/Screenshot_1.png");
        var sized = await SeedAsync("Pictures/IMG_1.png", width: 1920, height: 1080);
        var tagged = await SeedAsync("Pictures/IMG_2.jpg", screenshotTag: (0.9f, null));
        var weak = await SeedAsync("Pictures/IMG_3.jpg", screenshotTag: (0.3f, null));
        var rejected = await SeedAsync("Pictures/IMG_4.jpg", screenshotTag: (0.9f, TagReview.Rejected));
        var photo = await SeedAsync("Pictures/IMG_5.jpg", camera: "Canon");
        var unread = await SeedAsync("Pictures/Screenshot_2.png", metadata: ProcessingState.Pending);

        (await Finder().RunAsync(Token)).ShouldBe(new Ok<(int, int), string>((6, 3)));
        (await Finder().RunAsync(Token)).ShouldBe(new Ok<(int, int), string>((0, 0)));

        var photos = (await temporary.PhotosAsync()).ToDictionary(row => row.ItemId);
        photos[named].ScreenshotRule.ShouldBe(ScreenshotRule.Name);
        photos[sized].ScreenshotRule.ShouldBe(ScreenshotRule.ScreenSize);
        photos[tagged].ScreenshotRule.ShouldBe(ScreenshotRule.AiTag);
        new[] { weak, rejected, photo }.ShouldAllBe(id => photos[id].ScreenshotRule == null && photos[id].ScreenshotChecked);
        photos[unread].ScreenshotChecked.ShouldBeFalse();
    }

    [Fact]
    public async Task check_a_photo_again_once_it_is_marked_unchecked()
    {
        var photo = await SeedAsync("Pictures/IMG_2.jpg");
        _ = await Finder().RunAsync(Token);
        await using (var context = temporary.Database.CreateContext())
        {
            _ = context.PhotoTags.Add(new PhotoTag { ItemId = photo, Category = "Scene", Term = ScreenshotFinder.AiTerm, Score = 0.9f, Review = TagReview.Accepted });
            _ = await context.SaveChangesAsync(Token);
            _ = await context.Photos.ExecuteUpdateAsync(setters => setters.SetProperty(row => row.ScreenshotChecked, false), Token);
        }

        _ = await Finder().RunAsync(Token);

        (await temporary.PhotosAsync()).Single().ScreenshotRule.ShouldBe(ScreenshotRule.AiTag);
    }

    public void Dispose() => temporary.Dispose();

    private ScreenshotFinder Finder()
        => new(temporary.Database, new TagSettings(temporary.Database), new PerceptualHashWorker(temporary.Database, 1, TimeProvider.System, NullLogger<PerceptualHashWorker>.Instance),
            TimeProvider.System, NullLogger<ScreenshotFinder>.Instance);

    private async Task<Guid> SeedAsync(
        string path, int? width = 4000, int? height = 3000, string? camera = null, (float Score, TagReview? Review)? screenshotTag = null, ProcessingState metadata = ProcessingState.Done)
    {
        var database = await temporary.MigratedAsync();
        await using var context = database.CreateContext();
        var photo = new Photo
        {
            ItemId = Guid.NewGuid(), RelativePath = path, LocalPath = "/photos/" + path, ModifiedUtc = Modified, FirstSeenUtc = Modified, MetadataState = metadata,
            Width = width, Height = height, CameraMake = camera
        };
        _ = context.Photos.Add(photo);
        if (screenshotTag is { } tag)
        {
            _ = context.PhotoTags.Add(new PhotoTag { ItemId = photo.ItemId, Category = "Scene", Term = ScreenshotFinder.AiTerm, Score = tag.Score, Review = tag.Review });
        }

        _ = await context.SaveChangesAsync(Token);

        return photo.ItemId;
    }
}
