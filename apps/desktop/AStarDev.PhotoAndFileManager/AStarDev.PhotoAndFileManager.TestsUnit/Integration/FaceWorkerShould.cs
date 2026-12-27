using AStarDev.PhotoAndFileManager.Ai;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Integration;

/// <summary>The face stage on the real models and a real photo index.</summary>
public sealed class FaceWorkerShould : IDisposable
{
    private static readonly DateTimeOffset Modified = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryPhotoDatabase temporary = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task keep_every_face_of_every_hashed_photo_with_the_version()
    {
        var crew = await SeedAsync("crew.jpg");
        var earth = await SeedAsync("earth.jpg");

        var status = await Worker().RunAsync(Token);

        status.ShouldBe(new PhotoWorkerStatus(PhotoWorkerState.Idle, 0));
        var photos = await temporary.PhotosAsync();
        photos.ShouldAllBe(photo => photo.FaceState == ProcessingState.Done && photo.FaceVersion == FaceWorker.Version && photo.FaceFailure == null);
        var faces = await FacesAsync();
        faces.Count(face => face.ItemId == crew).ShouldBe(3);
        faces.ShouldNotContain(face => face.ItemId == earth);
        faces.ShouldAllBe(face => face.Embedding.Length == 256 && face.Landmarks.Length == 40 && face.Score > 0.9f && face.Sharpness > FaceWorker.MinimumSharpness);
    }

    [Fact]
    public async Task replace_the_faces_when_done_again_and_skip_a_photo_that_could_not_be_hashed()
    {
        var crew = await SeedAsync("crew.jpg", faceVersion: "older");
        var vector = await SeedAsync("vector.svg", hash: ProcessingState.Skipped, hashFailure: "SVG files are not hashed.");
        await using (var context = temporary.Database.CreateContext())
        {
            _ = context.Faces.Add(new PhotoFace { Id = Guid.NewGuid(), ItemId = crew, Embedding = [1, 2] });
            _ = await context.SaveChangesAsync(Token);
        }

        _ = await Worker().RunAsync(Token);

        (await FacesAsync()).Count(face => face.ItemId == crew && face.Embedding.Length == 256).ShouldBe(3);
        (await FacesAsync()).Count.ShouldBe(3);
        var skipped = (await temporary.PhotosAsync()).Single(photo => photo.ItemId == vector);
        (skipped.FaceState, skipped.FaceFailure).ShouldBe((ProcessingState.Skipped, "SVG files are not hashed."));
    }

    [Fact]
    public async Task drop_the_faces_with_their_photo()
    {
        var crew = await SeedAsync("crew.jpg");
        _ = await Worker().RunAsync(Token);

        await using var context = temporary.Database.CreateContext();
        _ = await context.Photos.Where(photo => photo.ItemId == crew).ExecuteDeleteAsync(Token);

        (await context.Faces.CountAsync(Token)).ShouldBe(0);
    }

    public void Dispose() => temporary.Dispose();

    private FaceWorker Worker() => new(temporary.Database, RealModels.Store, RealModels.Host, 1, TimeProvider.System, NullLogger<FaceWorker>.Instance);

    private async Task<List<PhotoFace>> FacesAsync()
    {
        await using var context = temporary.Database.CreateContext();

        return await context.Faces.ToListAsync(Token);
    }

    private async Task<Guid> SeedAsync(string fixture, ProcessingState hash = ProcessingState.Done, string? hashFailure = null, string? faceVersion = null)
    {
        var database = await temporary.MigratedAsync();
        await using var context = database.CreateContext();
        var photo = new Photo
        {
            ItemId = Guid.NewGuid(), RelativePath = $"Pictures/{fixture}", LocalPath = RealModels.Fixture(fixture), LocalHash = "hash-1", ModifiedUtc = Modified, FirstSeenUtc = Modified,
            MetadataState = ProcessingState.Done, PerceptualHashState = hash, PerceptualHashFailure = hashFailure,
            FaceState = faceVersion is null ? ProcessingState.Pending : ProcessingState.Done, FaceVersion = faceVersion
        };
        _ = context.Photos.Add(photo);
        _ = await context.SaveChangesAsync(Token);

        return photo.ItemId;
    }
}
