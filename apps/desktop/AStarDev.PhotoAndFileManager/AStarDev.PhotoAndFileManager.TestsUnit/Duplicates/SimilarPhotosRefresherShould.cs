using AStarDev.PhotoAndFileManager.Duplicates;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Duplicates;

public sealed class SimilarPhotosRefresherShould : IDisposable
{
    private readonly TemporaryPhotoDatabase temporary = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task wait_for_the_hash_worker_to_go_idle_then_pair_the_hashed_photos_every_idle_interval()
    {
        var database = await temporary.MigratedAsync();
        await SeedAsync("/p/a.jpg", 0);
        await SeedAsync("/p/b.jpg", 0b11);
        var time = new FakeTimeProvider();
        var hashes = new PerceptualHashWorker(database, 1, time, NullLogger<PerceptualHashWorker>.Instance);
        var refresher = new SimilarPhotosRefresher(new SimilarPhotos(database), hashes, time, NullLogger<SimilarPhotosRefresher>.Instance);

        await refresher.StartAsync(Token);
        time.Advance(PhotoStageWorker.IdleInterval);
        await Task.Delay(200, Token);
        (await PairsAsync()).ShouldBe(0);

        _ = await hashes.RunAsync(Token);
        time.Advance(PhotoStageWorker.IdleInterval);
        for (var attempt = 0; attempt < 500 && await PairsAsync() == 0; attempt++) await Task.Delay(10, Token);
        await refresher.StopAsync(Token);

        (await PairsAsync()).ShouldBe(1);
    }

    public void Dispose() => temporary.Dispose();

    private async Task<int> PairsAsync()
    {
        await using var context = temporary.Database.CreateContext();

        return await context.SimilarPairs.CountAsync(Token);
    }

    private async Task SeedAsync(string localPath, long pHash)
    {
        await using var context = temporary.Database.CreateContext();
        _ = context.Photos.Add(new Photo
        {
            ItemId = Guid.NewGuid(), RelativePath = localPath, LocalPath = localPath, LocalHash = localPath, MetadataState = ProcessingState.Done,
            PerceptualHashState = ProcessingState.Done, PHash = pHash, DHash = pHash, HashVersion = PerceptualHash.Version
        });
        _ = await context.SaveChangesAsync(Token);
    }
}
