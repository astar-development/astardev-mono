using AStarDev.PhotoAndFileManager.Cleanup;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Microsoft.Extensions.Logging.Abstractions;
using SkiaSharp;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Cleanup;

/// <summary>Scores the public-domain Armstrong portrait, the same portrait blurred, a black frame and a blown-out frame.</summary>
public sealed class PhotoQualityWorkerShould : IDisposable
{
    private static readonly DateTimeOffset Modified = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly string folder = Directory.CreateTempSubdirectory("quality-worker-").FullName;

    private static string Sharp => Path.Combine(AppContext.BaseDirectory, "Ai", "Fixtures", "armstrong.jpg");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task score_a_blurred_shot_far_less_sharp_than_the_same_shot_in_focus()
    {
        var sharp = await SeedAsync(Sharp);
        var blurred = await SeedAsync(Blurred());

        _ = await Worker().RunAsync(Token);

        var photos = await PhotosAsync();
        photos[sharp].ShouldSatisfyAllConditions(photo => photo.QualityState.ShouldBe(ProcessingState.Done), photo => photo.QualityVersion.ShouldBe(PhotoQualityWorker.Version));
        photos[blurred].Sharpness!.Value.ShouldBeLessThan(photos[sharp].Sharpness!.Value / 10);
        photos[sharp].DarkShare!.Value.ShouldBeLessThan(0.5f);
        photos[sharp].BrightShare!.Value.ShouldBeLessThan(0.5f);
    }

    [Fact]
    public async Task score_a_black_frame_dark_and_a_blown_out_frame_bright()
    {
        var black = await SeedAsync(Solid("black.jpg", SKColors.Black));
        var white = await SeedAsync(Solid("white.jpg", SKColors.White));

        _ = await Worker().RunAsync(Token);

        var photos = await PhotosAsync();
        (photos[black].DarkShare, photos[black].BrightShare).ShouldBe((1f, 0f));
        (photos[white].DarkShare, photos[white].BrightShare).ShouldBe((0f, 1f));
        photos[black].Sharpness.ShouldBe(0);
    }

    [Fact]
    public async Task wait_for_the_perceptual_hash_and_skip_a_photo_that_could_not_be_hashed_with_its_reason()
    {
        var unhashed = await SeedAsync(Sharp, hash: ProcessingState.Pending);
        var vector = await SeedAsync("/photos/vector.svg", hash: ProcessingState.Skipped, hashFailure: "SVG files are not hashed.");
        var gone = await SeedAsync(Path.Combine(folder, "gone.jpg"));

        _ = await Worker().RunAsync(Token);

        var photos = await PhotosAsync();
        photos[unhashed].QualityState.ShouldBe(ProcessingState.Pending);
        (photos[vector].QualityState, photos[vector].QualityFailure).ShouldBe((ProcessingState.Skipped, "SVG files are not hashed."));
        (photos[gone].QualityState, photos[gone].QualityFailure, photos[gone].Sharpness).ShouldBe((ProcessingState.Failed, "The file could not be decoded.", null));
    }

    [Fact]
    public async Task score_again_a_photo_scored_another_way()
    {
        var photo = await SeedAsync(Sharp, qualityVersion: 0);

        _ = await Worker().RunAsync(Token);

        (await PhotosAsync())[photo].ShouldSatisfyAllConditions(row => row.QualityVersion.ShouldBe(PhotoQualityWorker.Version), row => row.Sharpness.ShouldNotBe(-1));
    }

    public void Dispose()
    {
        temporary.Dispose();
        Directory.Delete(folder, true);
    }

    private PhotoQualityWorker Worker() => new(temporary.Database, 1, TimeProvider.System, NullLogger<PhotoQualityWorker>.Instance);

    private string Solid(string name, SKColor colour)
    {
        using var bitmap = new SKBitmap(320, 240);
        bitmap.Erase(colour);

        return SyntheticPhotos.Save(Path.Combine(folder, name), SyntheticPhotos.Jpeg(bitmap, 95));
    }

    private string Blurred()
    {
        using var sharp = SKBitmap.Decode(Sharp);
        using var surface = SKSurface.Create(new SKImageInfo(sharp.Width, sharp.Height));
        using (var blur = new SKPaint { ImageFilter = SKImageFilter.CreateBlur(6, 6) }) surface.Canvas.DrawBitmap(sharp, 0, 0, blur);
        using var image = surface.Snapshot();
        using var blurred = SKBitmap.FromImage(image);

        return SyntheticPhotos.Save(Path.Combine(folder, "blurred.jpg"), SyntheticPhotos.Jpeg(blurred, 95));
    }

    private async Task<Guid> SeedAsync(string localPath, ProcessingState hash = ProcessingState.Done, string? hashFailure = null, int? qualityVersion = null)
    {
        var database = await temporary.MigratedAsync();
        await using var context = database.CreateContext();
        var photo = new Photo
        {
            ItemId = Guid.NewGuid(), RelativePath = $"Pictures/{Guid.NewGuid():N}", LocalPath = localPath, LocalHash = "hash-1", ModifiedUtc = Modified, FirstSeenUtc = Modified,
            MetadataState = ProcessingState.Done, PerceptualHashState = hash, PerceptualHashFailure = hashFailure,
            QualityState = qualityVersion is null ? ProcessingState.Pending : ProcessingState.Done, QualityVersion = qualityVersion, Sharpness = qualityVersion is null ? null : -1
        };
        _ = context.Photos.Add(photo);
        _ = await context.SaveChangesAsync(Token);

        return photo.ItemId;
    }

    private async Task<Dictionary<Guid, Photo>> PhotosAsync() => (await temporary.PhotosAsync()).ToDictionary(photo => photo.ItemId);
}
