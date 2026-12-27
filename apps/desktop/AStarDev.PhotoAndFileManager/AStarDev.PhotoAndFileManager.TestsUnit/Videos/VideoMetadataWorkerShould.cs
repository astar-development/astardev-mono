using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.Wallpaper;
using AStarDev.PhotoAndFileManager.Videos;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Videos;

public sealed class VideoMetadataWorkerShould : IDisposable
{
    private static readonly DateTimeOffset Modified = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly FakeProcessRunner runner = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task store_each_videos_details_and_leave_photos_alone()
    {
        runner.Respond = (_, arguments) => arguments[0] == "-version"
            ? Result.Success<string, string>("ffprobe version 7")
            : Result.Success<string, string>("""{ "streams": [ { "codec_type": "video", "codec_name": "h264", "width": 1920, "height": 1080 } ], "format": { "duration": "90.5" } }""");
        var video = await SeedAsync("Videos/surf.mp4", isVideo: true);
        var photo = await SeedAsync("Pictures/beach.jpg", isVideo: false);

        var status = await Worker().RunAsync(Token);

        status.ShouldBe(new PhotoWorkerStatus(PhotoWorkerState.Idle, 0));
        var photos = (await temporary.PhotosAsync()).ToDictionary(row => row.ItemId);
        photos[video].ShouldSatisfyAllConditions(
            row => row.MetadataState.ShouldBe(ProcessingState.Done), row => row.DurationSeconds.ShouldBe(90.5), row => (row.Width, row.Height).ShouldBe((1920, 1080)), row => row.VideoCodec.ShouldBe("h264"));
        photos[photo].MetadataState.ShouldBe(ProcessingState.Pending);
        runner.Runs.Count(run => run.Arguments.Contains("/photos/Videos/surf.mp4")).ShouldBe(1);
    }

    [Fact]
    public async Task record_why_a_video_could_not_be_read()
    {
        runner.Respond = (_, arguments) => arguments[0] == "-version" ? Result.Success<string, string>("ffprobe") : Result.Failure<string, string>("ffprobe exited with code 1: moov atom not found");
        var video = await SeedAsync("Videos/broken.mp4", isVideo: true);

        _ = await Worker().RunAsync(Token);

        var row = (await temporary.PhotosAsync()).Single(photo => photo.ItemId == video);
        (row.MetadataState, row.MetadataFailure).ShouldBe((ProcessingState.Failed, "ffprobe exited with code 1: moov atom not found"));
    }

    [Fact]
    public async Task stop_with_how_to_install_ffmpeg_and_leave_the_videos_waiting_when_ffprobe_is_missing()
    {
        runner.FailWith = "No such file or directory";
        _ = await SeedAsync("Videos/surf.mp4", isVideo: true);

        var status = await Worker().RunAsync(Token);

        status.State.ShouldBe(PhotoWorkerState.Failed);
        status.Reason.ShouldNotBeNull().ShouldContain("sudo apt install ffmpeg");
        (await temporary.PhotosAsync()).Single().MetadataState.ShouldBe(ProcessingState.Pending);
        runner.Runs.ShouldHaveSingleItem().Arguments.ShouldBe(["-version"]);
    }

    public void Dispose() => temporary.Dispose();

    private VideoMetadataWorker Worker() => new(temporary.Database, new VideoProbe(runner), 1, TimeProvider.System, NullLogger<VideoMetadataWorker>.Instance);

    private async Task<Guid> SeedAsync(string path, bool isVideo)
    {
        var database = await temporary.MigratedAsync();
        await using var context = database.CreateContext();
        var photo = new Photo { ItemId = Guid.NewGuid(), RelativePath = path, LocalPath = "/photos/" + path, ModifiedUtc = Modified, FirstSeenUtc = Modified, IsVideo = isVideo };
        _ = context.Photos.Add(photo);
        _ = await context.SaveChangesAsync(Token);

        return photo.ItemId;
    }
}
