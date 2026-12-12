using AStarDev.CloudSync.IPC;
using AStarDev.PhotoManager.PhotoIndex;
using AStarDev.PhotoManager.Places;
using AStarDev.PhotoManager.TestsUnit.Daemon;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.PhotoManager.TestsUnit.PhotoIndex;

public sealed class PerceptualHashWorkerShould : IDisposable
{
    private static readonly DateTimeOffset Modified = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly string folder = Directory.CreateTempSubdirectory("perceptual-hash-worker-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task hash_every_pending_photo_on_disk_batch_by_batch(int threads)
    {
        var scene = Scene(1);
        var photos = await SeedManyAsync(PerceptualHashWorker.BatchSize + 1, scene);

        var status = await Worker(threads).RunAsync(Token);

        status.ShouldBe(new PhotoWorkerStatus(PhotoWorkerState.Idle, 0));
        var expected = PerceptualHashShould.Hash(scene);
        (await PhotosAsync()).Values.ShouldAllBe(photo => photo.PerceptualHashState == ProcessingState.Done && photo.PerceptualHashFailure == null
            && photo.DHash == expected.DHash && photo.PHash == expected.PHash && photo.HashVersion == PerceptualHash.Version && !photo.PairsFound);
        photos.Count.ShouldBe(PerceptualHashWorker.BatchSize + 1);
    }

    [Fact]
    public async Task stand_the_photo_upright_by_its_recorded_orientation_first()
    {
        using var upright = SyntheticPhotos.Scene(7, 400, 300);
        using var sideways = SyntheticPhotos.StoredSideways(upright);
        var stored = SyntheticPhotos.Save(Path.Combine(folder, "sideways.jpg"), SyntheticPhotos.Jpeg(sideways, 92));
        var photo = await SeedAsync(stored, orientation: 6);

        _ = await Worker().RunAsync(Token);

        var hashed = (await PhotosAsync())[photo];
        var expected = PerceptualHashShould.Hash(stored, 6);
        (hashed.DHash, hashed.PHash).ShouldBe((expected.DHash, expected.PHash));
        hashed.DHash.ShouldNotBe(PerceptualHashShould.Hash(stored).DHash);
    }

    [Fact]
    public async Task record_unreadable_missing_and_skipped_files_with_a_reason_and_carry_on()
    {
        var missing = await SeedAsync(Path.Combine(folder, "gone.jpg"));
        var broken = await SeedAsync(SyntheticPhotos.Save(Path.Combine(folder, "broken.jpg"), "not an image"u8.ToArray()));
        var vector = await SeedAsync(PhotoMetadataReaderShould.Fixture("vector.svg"));
        var heic = await SeedAsync(PhotoMetadataReaderShould.Fixture("header.heic"));
        var readable = await SeedAsync(Scene(1));

        _ = await Worker().RunAsync(Token);

        var photos = await PhotosAsync();
        (photos[missing].PerceptualHashState, photos[missing].PerceptualHashFailure).ShouldBe((ProcessingState.Failed, "The file is not on disk."));
        (photos[broken].PerceptualHashState, photos[broken].PerceptualHashFailure).ShouldBe((ProcessingState.Failed, "The file could not be decoded."));
        (photos[vector].PerceptualHashState, photos[vector].PerceptualHashFailure).ShouldBe((ProcessingState.Skipped, "SVG files are not hashed."));
        photos[heic].PerceptualHashState.ShouldBe(ProcessingState.Skipped);
        photos[heic].PerceptualHashFailure.ShouldNotBeNull().ShouldStartWith("Similarity is unavailable for this file");
        new[] { photos[missing], photos[broken], photos[vector], photos[heic] }.ShouldAllBe(photo => photo.DHash == null && photo.PHash == null && photo.HashVersion == null && !photo.PairsFound);
        photos[readable].PerceptualHashState.ShouldBe(ProcessingState.Done);
    }

    [Fact]
    public async Task leave_photos_not_on_disk_or_whose_metadata_is_unread_pending()
    {
        var cloudOnly = await SeedAsync(null);
        var unread = await SeedAsync(Scene(1), metadata: ProcessingState.Pending);
        var metadataFailed = await SeedAsync(Scene(1), metadata: ProcessingState.Failed);

        var status = await Worker().RunAsync(Token);

        status.ShouldBe(new PhotoWorkerStatus(PhotoWorkerState.Idle, 0));
        var photos = await PhotosAsync();
        (photos[cloudOnly].PerceptualHashState, photos[unread].PerceptualHashState, photos[metadataFailed].PerceptualHashState)
            .ShouldBe((ProcessingState.Pending, ProcessingState.Pending, ProcessingState.Done));
    }

    [Fact]
    public async Task hash_again_photos_hashed_by_an_older_version_only()
    {
        var older = await SeedAsync(Scene(1), hashed: (PerceptualHash.Version - 1, 11L, 22L));
        var current = await SeedAsync(Scene(1), hashed: (PerceptualHash.Version, 33L, 44L));

        _ = await Worker().RunAsync(Token);

        var photos = await PhotosAsync();
        var expected = PerceptualHashShould.Hash(Scene(1));
        (photos[older].DHash, photos[older].PHash, photos[older].HashVersion).ShouldBe((expected.DHash, expected.PHash, PerceptualHash.Version));
        (photos[current].DHash, photos[current].PHash, photos[current].HashVersion).ShouldBe((33L, 44L, PerceptualHash.Version));
    }

    [Fact]
    public async Task hash_nothing_while_paused_and_carry_on_when_resumed()
    {
        var photo = await SeedAsync(Scene(1));
        var worker = Worker();

        worker.Pause();
        var paused = await worker.RunAsync(Token);

        paused.ShouldBe(new PhotoWorkerStatus(PhotoWorkerState.Working, 1, Paused: true));
        (await PhotosAsync())[photo].PerceptualHashState.ShouldBe(ProcessingState.Pending);

        worker.Resume();
        var resumed = await worker.RunAsync(Token);

        resumed.ShouldBe(new PhotoWorkerStatus(PhotoWorkerState.Idle, 0));
        (await PhotosAsync())[photo].PerceptualHashState.ShouldBe(ProcessingState.Done);
    }

    [Fact]
    public async Task stop_after_the_batch_under_way_when_paused_with_that_batch_committed()
    {
        _ = await SeedManyAsync(PerceptualHashWorker.BatchSize + 1, Scene(1));
        var worker = Worker();
        worker.StatusChanged += status =>
        {
            if (status is { State: PhotoWorkerState.Working, Paused: false }) worker.Pause();
        };

        var status = await worker.RunAsync(Token);

        status.ShouldBe(new PhotoWorkerStatus(PhotoWorkerState.Working, 1, Paused: true));
        (await PhotosAsync()).Values.Count(photo => photo.PerceptualHashState == ProcessingState.Done).ShouldBe(PerceptualHashWorker.BatchSize);
    }

    [Fact]
    public async Task hash_a_photo_again_when_the_sync_resets_it_because_its_content_changed()
    {
        var daemon = new FakeDaemon { Statistics = new FileStatisticsView(1, 0, new NewFilesView(0, 0, 0), [], [], [], [], 0) };
        var listed = daemon.Images.Add("Pictures/photo.jpg") with { LocalPath = Scene(1) };
        daemon.Images.Put(listed);
        var database = await temporary.MigratedAsync();
        var sync = new PhotoIndexSync(database, () => daemon, PhotoIndexSync.DefaultInterval, TimeProvider.System, NullLogger<PhotoIndexSync>.Instance);
        var metadata = new PhotoMetadataWorker(database, 1, TimeProvider.System, new Gazetteer(), NullLogger<PhotoMetadataWorker>.Instance);
        var worker = Worker();
        _ = await sync.RunAsync(Token);
        _ = await metadata.RunAsync(Token);
        _ = await worker.RunAsync(Token);
        daemon.Images.Put(listed with { LocalHash = "hash-2", LocalPath = Scene(2) });
        _ = await sync.RunAsync(Token);
        (await PhotosAsync())[listed.ItemId].PerceptualHashState.ShouldBe(ProcessingState.Pending);

        _ = await metadata.RunAsync(Token);
        _ = await worker.RunAsync(Token);

        var photo = (await PhotosAsync())[listed.ItemId];
        (photo.PerceptualHashState, photo.DHash).ShouldBe((ProcessingState.Done, PerceptualHashShould.Hash(Scene(2)).DHash));
    }

    [Fact]
    public async Task not_record_what_it_hashed_when_the_file_changed_meanwhile()
    {
        var photo = await SeedAsync(Scene(1));
        var worker = Worker();
        var changed = false;
        worker.StatusChanged += status =>
        {
            if (changed || status.State != PhotoWorkerState.Working) return;

            changed = true;
            using var context = temporary.Database.CreateContext();
            _ = context.Photos.Where(row => row.ItemId == photo).ExecuteUpdate(setters => setters.SetProperty(row => row.LocalHash, "hash-2").SetProperty(row => row.LocalPath, Scene(2)));
        };

        _ = await worker.RunAsync(Token);

        (await PhotosAsync())[photo].DHash.ShouldBe(PerceptualHashShould.Hash(Scene(2)).DHash);
    }

    [Fact]
    public async Task stop_when_cancelled()
    {
        _ = await SeedAsync(Scene(1));

        _ = await Should.ThrowAsync<OperationCanceledException>(() => Worker().RunAsync(new CancellationToken(true)));
    }

    [Fact]
    public async Task hash_in_the_background_once_started()
    {
        var photo = await SeedAsync(Scene(1));
        var worker = Worker();
        var idle = new TaskCompletionSource();
        worker.StatusChanged += status =>
        {
            if (status.State == PhotoWorkerState.Idle) _ = idle.TrySetResult();
        };

        await worker.StartAsync(Token);
        await idle.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);
        await worker.StopAsync(Token);

        (await PhotosAsync())[photo].PerceptualHashState.ShouldBe(ProcessingState.Done);
    }

    public void Dispose()
    {
        temporary.Dispose();
        Directory.Delete(folder, true);
    }

    private PerceptualHashWorker Worker(int threads = 1) => new(temporary.Database, threads, TimeProvider.System, NullLogger<PerceptualHashWorker>.Instance);

    private string Scene(int seed)
    {
        var path = Path.Combine(folder, $"scene-{seed}.jpg");
        if (File.Exists(path)) return path;

        using var bitmap = SyntheticPhotos.Scene(seed, 320, 240);

        return SyntheticPhotos.Save(path, SyntheticPhotos.Jpeg(bitmap, 90));
    }

    private async Task<Guid> SeedAsync(string? localPath, int? orientation = null, ProcessingState metadata = ProcessingState.Done, (int Version, long DHash, long PHash)? hashed = null)
    {
        var database = await temporary.MigratedAsync();
        await using var context = database.CreateContext();
        var photo = new Photo
        {
            ItemId = Guid.NewGuid(), RelativePath = $"Pictures/{Guid.NewGuid():N}", LocalPath = localPath, LocalHash = "hash-1", ModifiedUtc = Modified, FirstSeenUtc = Modified,
            Orientation = orientation, MetadataState = metadata, PairsFound = true
        };
        if (hashed is var (version, dHash, pHash)) (photo.PerceptualHashState, photo.HashVersion, photo.DHash, photo.PHash) = (ProcessingState.Done, version, dHash, pHash);
        _ = context.Photos.Add(photo);
        _ = await context.SaveChangesAsync(Token);

        return photo.ItemId;
    }

    private async Task<List<Guid>> SeedManyAsync(int count, string localPath)
    {
        var photos = new List<Guid>();
        for (var number = 0; number < count; number++) photos.Add(await SeedAsync(localPath));

        return photos;
    }

    private async Task<Dictionary<Guid, Photo>> PhotosAsync() => (await temporary.PhotosAsync()).ToDictionary(photo => photo.ItemId);
}
