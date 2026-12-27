using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.PhotoIndex;

namespace AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;

public sealed class PhotoStageWorkerShould : IDisposable
{
    private static readonly DateTimeOffset Modified = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryPhotoDatabase temporary = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task refresh_the_pending_count_every_hundred_batches_and_account_for_committed_photos()
    {
        var photoCount = PhotoStageWorker.BatchSize * PhotoStageWorker.PendingCountRefreshBatchInterval;
        var database = await temporary.MigratedAsync();
        await using (var context = database.CreateContext())
        {
            context.Photos.AddRange(Enumerable.Range(0, photoCount).Select(CreatePhoto));
            _ = await context.SaveChangesAsync(Token);
        }

        var worker = new CountingWorker(database);
        var pending = new List<long>();
        worker.StatusChanged += status =>
        {
            if (status.State == PhotoWorkerState.Working) pending.Add(status.Pending);
        };

        (await worker.RunAsync(Token)).ShouldBe(new PhotoWorkerStatus(PhotoWorkerState.Idle, 0));

        pending.Count.ShouldBe(PhotoStageWorker.PendingCountRefreshBatchInterval + 1);
        pending[0].ShouldBe(photoCount);
        pending[1].ShouldBe(photoCount - PhotoStageWorker.BatchSize);
        pending[PhotoStageWorker.PendingCountRefreshBatchInterval - 1].ShouldBe(PhotoStageWorker.BatchSize);
        pending[PhotoStageWorker.PendingCountRefreshBatchInterval].ShouldBe(1);
        pending[^1].ShouldBe(1);
    }

    public void Dispose() => temporary.Dispose();

    private static Photo CreatePhoto(int number) => new()
    {
        ItemId = Guid.NewGuid(),
        RelativePath = $"Pictures/{number:D5}.jpg",
        LocalPath = $"/photos/{number:D5}.jpg",
        LocalHash = "hash-1",
        ModifiedUtc = Modified,
        FirstSeenUtc = Modified
    };

    private sealed class CountingWorker(PhotoDatabase database) : PhotoStageWorker(database, 1, TimeProvider.System, photo => photo.MetadataState == ProcessingState.Pending)
    {
        private readonly PhotoDatabase database = database;
        private int addedPhoto;

        protected override Func<Photo, PhotoIndexDbContext, bool> Process(Photo photo)
        {
            if (Interlocked.Exchange(ref addedPhoto, 1) == 0)
            {
                using var context = database.CreateContext();
                _ = context.Photos.Add(CreatePhoto(PhotoStageWorker.BatchSize * PhotoStageWorker.PendingCountRefreshBatchInterval));
                _ = context.SaveChanges();
            }

            return (row, _) =>
            {
                row.MetadataState = ProcessingState.Done;

                return true;
            };
        }

        protected override void LogBatch(int done, int notDone)
        {
        }

        protected override void LogFailure(string reason)
        {
        }
    }
}
