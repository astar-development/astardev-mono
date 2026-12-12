using AStarDev.CloudSync.IPC;
using AStarDev.PhotoManager.PhotoIndex;
using AStarDev.PhotoManager.Places;
using AStarDev.PhotoManager.TestsUnit.Daemon;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace AStarDev.PhotoManager.TestsUnit.PhotoIndex;

public sealed class PhotoMetadataWorkerShould : IDisposable
{
    private static readonly DateTimeOffset Modified = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryPhotoDatabase temporary = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task read_every_pending_photo_on_disk_batch_by_batch(int threads)
    {
        var jpeg = await SeedAsync(PhotoMetadataReaderShould.Fixture("full-exif.jpg"));
        var pngs = await SeedManyAsync(PhotoMetadataWorker.BatchSize + 1, PhotoMetadataReaderShould.Fixture("no-exif.png"));

        var status = await Worker(threads).RunAsync(Token);

        status.ShouldBe(new PhotoWorkerStatus(PhotoWorkerState.Idle, 0));
        var photos = await PhotosAsync();
        photos.Values.ShouldAllBe(photo => photo.MetadataState == ProcessingState.Done && photo.MetadataFailure == null);
        (photos[jpeg].CameraModel, photos[jpeg].Width, photos[jpeg].DateTakenEstimated).ShouldBe(("iPhone 15 Pro", 16, false));
        (photos[pngs[0]].Width, photos[pngs[0]].DateTaken, photos[pngs[0]].DateTakenOffsetMinutes, photos[pngs[0]].DateTakenEstimated)
            .ShouldBe((12, new DateTime(2026, 6, 1, 14, 0, 0), 120, true));
    }

    [Fact]
    public async Task name_the_place_of_a_photo_with_a_gps_position_and_leave_others_unnamed()
    {
        var jpeg = await SeedAsync(PhotoMetadataReaderShould.Fixture("full-exif.jpg"));
        var png = await SeedAsync(PhotoMetadataReaderShould.Fixture("no-exif.png"));

        _ = await Worker().RunAsync(Token);

        var photos = await PhotosAsync();
        (photos[jpeg].Town, photos[jpeg].Region, photos[jpeg].Country).ShouldBe(("London", "England", "United Kingdom"));
        (photos[png].Town, photos[png].Region, photos[png].Country).ShouldBe((null, null, null));
    }

    [Fact]
    public async Task record_unreadable_missing_and_skipped_files_with_a_reason_and_carry_on()
    {
        var corrupt = Path.Combine(Path.GetDirectoryName(temporary.Database.Path)!, "corrupt.jpg");
        var missing = await SeedAsync(Path.Combine(Path.GetDirectoryName(temporary.Database.Path)!, "gone.jpg"));
        var unreadable = await SeedAsync(corrupt);
        File.WriteAllText(corrupt, "not an image");
        var vector = await SeedAsync(PhotoMetadataReaderShould.Fixture("vector.svg"));
        var readable = await SeedAsync(PhotoMetadataReaderShould.Fixture("full-exif.jpg"));

        _ = await Worker().RunAsync(Token);

        var photos = await PhotosAsync();
        (photos[missing].MetadataState, photos[missing].MetadataFailure).ShouldBe((ProcessingState.Failed, "The file is not on disk."));
        photos[unreadable].MetadataState.ShouldBe(ProcessingState.Failed);
        photos[unreadable].MetadataFailure.ShouldNotBeNullOrWhiteSpace();
        (photos[vector].MetadataState, photos[vector].MetadataFailure).ShouldBe((ProcessingState.Skipped, "SVG files are skipped."));
        photos[readable].MetadataState.ShouldBe(ProcessingState.Done);
    }

    [Fact]
    public async Task leave_photos_that_are_not_on_disk_pending()
    {
        var cloudOnly = await SeedAsync(null);

        var status = await Worker().RunAsync(Token);

        status.ShouldBe(new PhotoWorkerStatus(PhotoWorkerState.Idle, 0));
        (await PhotosAsync())[cloudOnly].MetadataState.ShouldBe(ProcessingState.Pending);
    }

    [Fact]
    public async Task read_nothing_while_paused_and_carry_on_when_resumed()
    {
        var photo = await SeedAsync(PhotoMetadataReaderShould.Fixture("full-exif.jpg"));
        var worker = Worker();
        var reported = new List<PhotoWorkerStatus>();
        worker.StatusChanged += reported.Add;

        worker.Pause();
        var paused = await worker.RunAsync(Token);

        worker.IsPaused.ShouldBeTrue();
        reported[0].Paused.ShouldBeTrue();
        paused.ShouldBe(new PhotoWorkerStatus(PhotoWorkerState.Working, 1, Paused: true));
        (await PhotosAsync())[photo].MetadataState.ShouldBe(ProcessingState.Pending);

        worker.Resume();
        var resumed = await worker.RunAsync(Token);

        worker.IsPaused.ShouldBeFalse();
        resumed.ShouldBe(new PhotoWorkerStatus(PhotoWorkerState.Idle, 0));
        (await PhotosAsync())[photo].MetadataState.ShouldBe(ProcessingState.Done);
    }

    [Fact]
    public async Task stop_after_the_batch_under_way_when_paused_with_that_batch_committed()
    {
        _ = await SeedManyAsync(PhotoMetadataWorker.BatchSize + 1, PhotoMetadataReaderShould.Fixture("no-exif.png"));
        var worker = Worker();
        worker.StatusChanged += status =>
        {
            if (status is { State: PhotoWorkerState.Working, Paused: false }) worker.Pause();
        };

        var status = await worker.RunAsync(Token);

        status.ShouldBe(new PhotoWorkerStatus(PhotoWorkerState.Working, 1, Paused: true));
        (await PhotosAsync()).Values.Count(photo => photo.MetadataState == ProcessingState.Done).ShouldBe(PhotoMetadataWorker.BatchSize);
    }

    [Fact]
    public async Task read_a_photo_again_when_the_sync_resets_it_because_its_content_changed()
    {
        var daemon = new FakeDaemon { Statistics = new FileStatisticsView(1, 0, new NewFilesView(0, 0, 0), [], [], [], [], 0) };
        var listed = daemon.Images.Add("Pictures/photo.jpg") with { LocalPath = PhotoMetadataReaderShould.Fixture("full-exif.jpg") };
        daemon.Images.Put(listed);
        var sync = new PhotoIndexSync(await temporary.MigratedAsync(), () => daemon, PhotoIndexSync.DefaultInterval, TimeProvider.System, NullLogger<PhotoIndexSync>.Instance);
        var worker = Worker();
        _ = await sync.RunAsync(Token);
        _ = await worker.RunAsync(Token);
        daemon.Images.Put(listed with { LocalHash = "hash-2", LocalPath = PhotoMetadataReaderShould.Fixture("no-exif.png") });
        _ = await sync.RunAsync(Token);
        (await PhotosAsync())[listed.ItemId].MetadataState.ShouldBe(ProcessingState.Pending);

        _ = await worker.RunAsync(Token);

        var photo = (await PhotosAsync())[listed.ItemId];
        (photo.MetadataState, photo.Width, photo.CameraModel, photo.DateTakenEstimated).ShouldBe((ProcessingState.Done, 12, null, true));
    }

    [Fact]
    public async Task not_record_what_it_read_when_the_file_changed_meanwhile()
    {
        var photo = await SeedAsync(PhotoMetadataReaderShould.Fixture("full-exif.jpg"));
        var worker = Worker();
        var changed = false;
        worker.StatusChanged += status =>
        {
            if (changed || status.State != PhotoWorkerState.Working) return;

            changed = true;
            using var context = temporary.Database.CreateContext();
            _ = context.Photos.Where(row => row.ItemId == photo)
                .ExecuteUpdate(setters => setters.SetProperty(row => row.LocalHash, "hash-2").SetProperty(row => row.LocalPath, PhotoMetadataReaderShould.Fixture("no-exif.png")));
        };

        _ = await worker.RunAsync(Token);

        var read = (await PhotosAsync())[photo];
        (read.MetadataState, read.Width, read.CameraModel).ShouldBe((ProcessingState.Done, 12, null));
    }

    [Fact]
    public async Task stop_when_cancelled()
    {
        _ = await SeedAsync(PhotoMetadataReaderShould.Fixture("full-exif.jpg"));

        _ = await Should.ThrowAsync<OperationCanceledException>(() => Worker().RunAsync(new CancellationToken(true)));
    }

    [Fact]
    public async Task read_in_the_background_once_started()
    {
        var photo = await SeedAsync(PhotoMetadataReaderShould.Fixture("full-exif.jpg"));
        var worker = Worker();
        var idle = new TaskCompletionSource();
        worker.StatusChanged += status =>
        {
            if (status.State == PhotoWorkerState.Idle) _ = idle.TrySetResult();
        };

        await worker.StartAsync(Token);
        await idle.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);
        await worker.StopAsync(Token);

        (await PhotosAsync())[photo].MetadataState.ShouldBe(ProcessingState.Done);
    }

    public void Dispose() => temporary.Dispose();

    private PhotoMetadataWorker Worker(int threads = 1)
    {
        var time = new FakeTimeProvider();
        time.SetLocalTimeZone(TimeZoneInfo.FindSystemTimeZoneById("Europe/Paris"));

        return new(temporary.Database, threads, time, new Gazetteer(), NullLogger<PhotoMetadataWorker>.Instance);
    }

    private async Task<Guid> SeedAsync(string? localPath) => (await SeedManyAsync(1, localPath))[0];

    private async Task<List<Guid>> SeedManyAsync(int count, string? localPath)
    {
        var database = await temporary.MigratedAsync();
        await using var context = database.CreateContext();
        var photos = Enumerable.Range(0, count).Select(number => new Photo
        {
            ItemId = Guid.NewGuid(), RelativePath = $"Pictures/{Guid.NewGuid():N}", LocalPath = localPath, LocalHash = "hash-1", ModifiedUtc = Modified, FirstSeenUtc = Modified
        }).ToList();
        context.Photos.AddRange(photos);
        _ = await context.SaveChangesAsync(Token);

        return [.. photos.Select(photo => photo.ItemId)];
    }

    private async Task<Dictionary<Guid, Photo>> PhotosAsync() => (await temporary.PhotosAsync()).ToDictionary(photo => photo.ItemId);
}
