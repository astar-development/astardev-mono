using AStarDev.PhotoAndFileManager.Ai;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SkiaSharp;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Ai;

/// <summary>Runs the CLIP stage on a fake image encoder that returns each colour plane's mean, so the stored vector says what the photo was.</summary>
public sealed class ClipEmbeddingWorkerShould : IDisposable
{
    private static readonly DateTimeOffset Modified = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly string folder = Directory.CreateTempSubdirectory("clip-worker-").FullName;
    private readonly FakeModelServer server = new();
    private readonly InferenceHost host = new(1);
    private readonly ModelStore store;

    public ClipEmbeddingWorkerShould()
    {
        store = new ModelStore(Path.Combine(folder, "models"), server.Client(), NullLogger<ModelStore>.Instance);
        var model = store.PathOf(AiModels.ClipImage);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(model)!);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Ai", "Fixtures", "fake-clip-image.onnx"), model);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task store_a_unit_length_embedding_with_the_model_version_for_every_hashed_photo()
    {
        var red = await SeedAsync(Solid("red.jpg", SKColors.Red));
        var blue = await SeedAsync(Solid("blue.jpg", SKColors.Blue));

        var status = await Worker().RunAsync(Token);

        status.ShouldBe(new PhotoWorkerStatus(PhotoWorkerState.Idle, 0));
        var photos = await PhotosAsync();
        new[] { photos[red], photos[blue] }.ShouldAllBe(photo => photo.ClipState == ProcessingState.Done && photo.ClipVersion == ClipEmbeddingWorker.Version && photo.ClipFailure == null);
        var embeddings = await EmbeddingsAsync();
        Embedding.Similarity(embeddings[red], embeddings[blue]).ShouldBeLessThan(0.5f);
        Embedding.Similarity(embeddings[red], embeddings[red]).ShouldBe(1f, 1e-3f);
        server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task wait_for_the_perceptual_hash_and_skip_a_photo_that_could_not_be_hashed_with_its_reason()
    {
        var unhashed = await SeedAsync(Solid("red.jpg", SKColors.Red), hash: ProcessingState.Pending);
        var vector = await SeedAsync("/photos/vector.svg", hash: ProcessingState.Skipped, hashFailure: "SVG files are not hashed.");

        _ = await Worker().RunAsync(Token);

        var photos = await PhotosAsync();
        photos[unhashed].ClipState.ShouldBe(ProcessingState.Pending);
        (photos[vector].ClipState, photos[vector].ClipFailure).ShouldBe((ProcessingState.Skipped, "SVG files are not hashed."));
        (await EmbeddingsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task record_a_photo_that_cannot_be_decoded_any_more_as_failed()
    {
        var gone = await SeedAsync(Path.Combine(folder, "gone.jpg"));

        _ = await Worker().RunAsync(Token);

        var photo = (await PhotosAsync())[gone];
        (photo.ClipState, photo.ClipFailure).ShouldBe((ProcessingState.Failed, "The file could not be decoded."));
    }

    [Fact]
    public async Task embed_again_a_photo_embedded_by_another_version_and_replace_its_embedding()
    {
        var photo = await SeedAsync(Solid("red.jpg", SKColors.Red), clipVersion: "older");
        await using (var context = temporary.Database.CreateContext())
        {
            _ = context.PhotoEmbeddings.Add(new PhotoEmbedding { ItemId = photo, Vector = Embedding.ToBytes([0f, 0f, 1f]) });
            _ = await context.SaveChangesAsync(Token);
        }

        _ = await Worker().RunAsync(Token);

        (await PhotosAsync())[photo].ClipVersion.ShouldBe(ClipEmbeddingWorker.Version);
        (await EmbeddingsAsync())[photo][0].ShouldBeGreaterThan(0.5f);
    }

    [Fact]
    public async Task drop_the_embedding_with_its_photo()
    {
        var photo = await SeedAsync(Solid("red.jpg", SKColors.Red));
        _ = await Worker().RunAsync(Token);

        await using var context = temporary.Database.CreateContext();
        _ = await context.Photos.Where(row => row.ItemId == photo).ExecuteDeleteAsync(Token);

        (await context.PhotoEmbeddings.CountAsync(Token)).ShouldBe(0);
    }

    public void Dispose()
    {
        host.Dispose();
        temporary.Dispose();
        Directory.Delete(folder, true);
    }

    private ClipEmbeddingWorker Worker() => new(temporary.Database, store, host, 1, TimeProvider.System, NullLogger<ClipEmbeddingWorker>.Instance);

    private string Solid(string name, SKColor colour)
    {
        using var bitmap = new SKBitmap(320, 240);
        bitmap.Erase(colour);

        return SyntheticPhotos.Save(Path.Combine(folder, name), SyntheticPhotos.Jpeg(bitmap, 95));
    }

    private async Task<Guid> SeedAsync(string localPath, ProcessingState hash = ProcessingState.Done, string? hashFailure = null, string? clipVersion = null)
    {
        var database = await temporary.MigratedAsync();
        await using var context = database.CreateContext();
        var photo = new Photo
        {
            ItemId = Guid.NewGuid(), RelativePath = $"Pictures/{Guid.NewGuid():N}", LocalPath = localPath, LocalHash = "hash-1", ModifiedUtc = Modified, FirstSeenUtc = Modified,
            MetadataState = ProcessingState.Done, Width = 320, Height = 240, PerceptualHashState = hash, PerceptualHashFailure = hashFailure,
            ClipState = clipVersion is null ? ProcessingState.Pending : ProcessingState.Done, ClipVersion = clipVersion
        };
        _ = context.Photos.Add(photo);
        _ = await context.SaveChangesAsync(Token);

        return photo.ItemId;
    }

    private async Task<Dictionary<Guid, Photo>> PhotosAsync() => (await temporary.PhotosAsync()).ToDictionary(photo => photo.ItemId);

    private async Task<Dictionary<Guid, float[]>> EmbeddingsAsync()
    {
        await using var context = temporary.Database.CreateContext();

        return await context.PhotoEmbeddings.ToDictionaryAsync(row => row.ItemId, row => Embedding.FromBytes(row.Vector), Token);
    }
}
