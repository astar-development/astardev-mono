using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Ai;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Ai;

public sealed class ModelStageWorkerShould : IDisposable
{
    private static readonly DateTimeOffset Modified = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly string models = Directory.CreateTempSubdirectory("model-stage-worker-").FullName;
    private readonly FakeModelServer server = new();
    private readonly InferenceHost host = new(1);
    private readonly AiModel tiny;

    public ModelStageWorkerShould() => tiny = server.Serve("tiny", File.ReadAllBytes(InferenceHostShould.TinyModel));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task download_its_models_before_the_first_batch_then_run_them_on_every_pending_photo_batch_by_batch()
    {
        _ = await SeedAsync(PhotoStageWorker.BatchSize + 1);
        var worker = Worker();
        var states = new List<PhotoWorkerState>();
        worker.StatusChanged += status => states.Add(status.State);

        var status = await worker.RunAsync(Token);

        status.ShouldBe(new PhotoWorkerStatus(PhotoWorkerState.Idle, 0));
        states[0].ShouldBe(PhotoWorkerState.Preparing);
        server.Requests.Count.ShouldBe(1);
        (await temporary.PhotosAsync()).ShouldAllBe(photo => photo.MetadataState == ProcessingState.Done && photo.Width == 42);
    }

    [Fact]
    public async Task download_nothing_while_no_photo_is_pending()
    {
        _ = await temporary.MigratedAsync();

        var status = await Worker().RunAsync(Token);

        status.ShouldBe(new PhotoWorkerStatus(PhotoWorkerState.Idle, 0));
        server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task fail_with_the_reason_while_offline_and_carry_on_once_back_online()
    {
        _ = await SeedAsync(3);
        var worker = Worker();
        server.Offline = true;

        var offline = await worker.RunAsync(Token);

        offline.State.ShouldBe(PhotoWorkerState.Failed);
        offline.Pending.ShouldBe(3);
        offline.Reason.ShouldNotBeNull().ShouldStartWith("tiny could not be downloaded");
        (await temporary.PhotosAsync()).ShouldAllBe(photo => photo.MetadataState == ProcessingState.Pending);

        server.Offline = false;
        var online = await worker.RunAsync(Token);

        online.ShouldBe(new PhotoWorkerStatus(PhotoWorkerState.Idle, 0));
        (await temporary.PhotosAsync()).ShouldAllBe(photo => photo.MetadataState == ProcessingState.Done);
    }

    [Fact]
    public async Task carry_on_after_a_restart_from_the_photos_still_pending_without_downloading_again()
    {
        _ = await SeedAsync(PhotoStageWorker.BatchSize + 1);
        var first = Worker();
        first.StatusChanged += status =>
        {
            if (status is { State: PhotoWorkerState.Working, Paused: false }) first.Pause();
        };
        var stopped = await first.RunAsync(Token);
        stopped.ShouldBe(new PhotoWorkerStatus(PhotoWorkerState.Working, 1, Paused: true));

        var restarted = await Worker().RunAsync(Token);

        restarted.ShouldBe(new PhotoWorkerStatus(PhotoWorkerState.Idle, 0));
        (await temporary.PhotosAsync()).ShouldAllBe(photo => photo.MetadataState == ProcessingState.Done);
        server.Requests.Count.ShouldBe(1);
    }

    public void Dispose()
    {
        host.Dispose();
        temporary.Dispose();
        Directory.Delete(models, true);
    }

    private DoublingWorker Worker() => new(temporary.Database, new ModelStore(models, server.Client(), NullLogger<ModelStore>.Instance), host, tiny);

    private async Task<int> SeedAsync(int count)
    {
        var database = await temporary.MigratedAsync();
        await using var context = database.CreateContext();
        for (var number = 0; number < count; number++)
        {
            _ = context.Photos.Add(new Photo
            {
                ItemId = Guid.NewGuid(), RelativePath = $"Pictures/{number:D4}.jpg", LocalPath = $"/photos/{number:D4}.jpg", LocalHash = "hash-1", ModifiedUtc = Modified, FirstSeenUtc = Modified, Width = 21
            });
        }

        return await context.SaveChangesAsync(Token);
    }

    /// <summary>Doubles each pending photo's width with the tiny model, standing in for a real AI stage.</summary>
    private sealed class DoublingWorker(PhotoDatabase database, ModelStore store, InferenceHost host, AiModel tiny)
        : ModelStageWorker(database, store, host, 1, TimeProvider.System, photo => photo.MetadataState == ProcessingState.Pending)
    {
        public override IReadOnlyList<AiModel> Models => [tiny];

        protected override Result<Unit, string> Load()
        {
            _ = Host.Session(PathOf(tiny));

            return Unit.Instance;
        }

        protected override Func<Photo, PhotoIndexDbContext, bool> Process(Photo photo)
        {
            var doubled = (int)InferenceHostShould.Double(Host, [photo.Width!.Value])[0];

            return (row, _) =>
            {
                (row.Width, row.MetadataState) = (doubled, ProcessingState.Done);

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
