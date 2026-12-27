using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.TestsUnit.Wallpaper;
using AStarDev.PhotoAndFileManager.Videos;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Videos;

public sealed class VideoProbeShould
{
    private const string Phone = """
        {
          "streams": [
            { "index": 0, "codec_name": "aac", "codec_type": "audio" },
            { "index": 1, "codec_name": "hevc", "codec_type": "video", "width": 1920, "height": 1080, "duration": "12.400000",
              "tags": { "rotate": "90", "creation_time": "2026-07-14T09:30:05.000000Z" } }
          ],
          "format": { "filename": "/v/a.mov", "duration": "12.512000", "size": "30000000", "tags": { "creation_time": "2026-07-14T09:30:00.000000Z" } }
        }
        """;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void read_the_duration_size_codec_and_recording_time_turning_a_rotated_phone_video_upright()
        => VideoProbe.Parse(Phone).ShouldBe(Result.Success<VideoDetails, string>(
            new VideoDetails(TimeSpan.FromSeconds(12.512), 1080, 1920, "hevc", new DateTimeOffset(2026, 7, 14, 9, 30, 0, TimeSpan.Zero))));

    [Fact]
    public void read_a_rotation_from_side_data_and_the_streams_duration_when_the_format_has_none()
    {
        const string json = """
            { "streams": [ { "codec_type": "video", "codec_name": "h264", "width": 3840, "height": 2160, "duration": "3.0", "side_data_list": [ { "side_data_type": "Display Matrix", "rotation": -90 } ] } ],
              "format": { } }
            """;

        VideoProbe.Parse(json).ShouldBe(Result.Success<VideoDetails, string>(new VideoDetails(TimeSpan.FromSeconds(3), 2160, 3840, "h264", null)));
    }

    [Fact]
    public void say_when_a_file_has_no_video_stream_or_the_output_is_not_json()
    {
        VideoProbe.Parse("""{ "streams": [ { "codec_type": "audio" } ], "format": {} }""").ShouldBe(Result.Failure<VideoDetails, string>("The file has no video stream."));
        VideoProbe.Parse("not json").ShouldBeOfType<Fail<VideoDetails, string>>().Error.ShouldStartWith("ffprobe's output could not be read:");
    }

    [Fact]
    public async Task run_ffprobe_with_the_path_as_one_argument_after_the_options()
    {
        var runner = new FakeProcessRunner { Respond = (_, _) => Result.Success<string, string>(Phone) };

        var details = await new VideoProbe(runner).ReadAsync("/home/ada/My Videos/-odd name.mov", Token);

        details.ShouldBeOfType<Ok<VideoDetails, string>>().Value.Codec.ShouldBe("hevc");
        var (program, arguments) = runner.Runs.ShouldHaveSingleItem();
        program.ShouldBe("ffprobe");
        arguments.ShouldBe(["-v", "error", "-print_format", "json", "-show_format", "-show_streams", "--", "/home/ada/My Videos/-odd name.mov"]);
    }

    [Fact]
    public async Task say_how_to_install_ffmpeg_when_ffprobe_is_missing()
    {
        var runner = new FakeProcessRunner { FailWith = "An error occurred trying to start process 'ffprobe'. No such file or directory" };

        var checkedProbe = await new VideoProbe(runner).CheckAsync(Token);

        var reason = checkedProbe.ShouldBeOfType<Fail<Unit, string>>().Error;
        reason.ShouldContain("sudo dnf install ffmpeg-free");
        reason.ShouldContain("sudo apt install ffmpeg");
        reason.ShouldContain("No such file or directory");
    }
}
