using System.Globalization;
using System.Text.Json;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Wallpaper;

namespace AStarDev.PhotoAndFileManager.Videos;

/// <summary>What <c>ffprobe</c> says about a video.</summary>
/// <param name="Duration">How long it runs; none when ffprobe does not say.</param>
/// <param name="Width">The picture's width as shown, after any rotation.</param>
/// <param name="Height">The picture's height as shown, after any rotation.</param>
/// <param name="Codec">The video codec, such as <c>h264</c> or <c>hevc</c>.</param>
/// <param name="Recorded">When it was recorded, from its creation time; none when it does not say.</param>
internal sealed record VideoDetails(TimeSpan? Duration, int? Width, int? Height, string? Codec, DateTimeOffset? Recorded);

/// <summary>Reads a video's duration, size, codec and recording time with <c>ffprobe</c> from ffmpeg, run with an argument list, never through a shell.</summary>
/// <param name="runner">Runs ffprobe.</param>
internal sealed class VideoProbe(IProcessRunner runner)
{
    /// <summary>The program that reads video details.</summary>
    public const string Program = "ffprobe";

    /// <summary>What to tell a user whose machine has no ffprobe.</summary>
    public const string InstallHint = "ffprobe, part of ffmpeg, is needed to read videos. Install ffmpeg: on Fedora 'sudo dnf install ffmpeg-free' (or 'ffmpeg' from RPM Fusion); on Linux Mint 'sudo apt install ffmpeg'.";

    /// <summary>Checks that ffprobe runs.</summary>
    /// <returns><see cref="Unit"/>; or why not, with how to install it.</returns>
    public async Task<Result<Unit, string>> CheckAsync(CancellationToken cancellationToken)
        => (await runner.RunAsync(Program, ["-version"], cancellationToken)).Match(Result.Success<Unit, string>, reason => Result.Failure<Unit, string>($"{InstallHint} ({reason})"));

    /// <summary>Reads the details of the video at <paramref name="path"/>.</summary>
    /// <returns>The details; or why ffprobe could not read them.</returns>
    public async Task<Result<VideoDetails, string>> ReadAsync(string path, CancellationToken cancellationToken)
        => (await runner.ReadAsync(Program, ["-v", "error", "-print_format", "json", "-show_format", "-show_streams", "--", path], cancellationToken)).Bind(Parse);

    /// <summary>Reads ffprobe's JSON output.</summary>
    /// <returns>The details; or why the output could not be read, or that it has no video stream.</returns>
    public static Result<VideoDetails, string> Parse(string json)
        => Try.Run(() =>
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var video = root.TryGetProperty("streams", out var streams)
                ? streams.EnumerateArray().FirstOrDefault(stream => Text(stream, "codec_type") == "video")
                : default;
            if (video.ValueKind != JsonValueKind.Object) return Result.Failure<VideoDetails, string>("The file has no video stream.");

            var format = root.TryGetProperty("format", out var found) ? found : default;
            var seconds = Number(format, "duration") ?? Number(video, "duration");
            var (width, height) = (Integer(video, "width"), Integer(video, "height"));
            if (Math.Abs(Rotation(video)) % 180 == 90) (width, height) = (height, width);
            var recorded = Tag(format, "creation_time") ?? Tag(video, "creation_time");

            return Result.Success<VideoDetails, string>(new VideoDetails(
                seconds is { } value ? TimeSpan.FromSeconds(value) : null, width, height, Text(video, "codec_name"),
                DateTimeOffset.TryParse(recorded, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var when) && when.Year > 1970 ? when : null));
        }).Match(details => details, exception => Result.Failure<VideoDetails, string>($"ffprobe's output could not be read: {exception.Message}"));

    // Phones record upright video as landscape with a rotation, in a tag (older ffmpeg) or in side data (newer).
    private static int Rotation(JsonElement video)
    {
        if (Tag(video, "rotate") is { } tag && int.TryParse(tag, CultureInfo.InvariantCulture, out var rotate)) return rotate;

        return video.TryGetProperty("side_data_list", out var sides)
            ? sides.EnumerateArray().Select(side => Integer(side, "rotation")).OfType<int>().FirstOrDefault()
            : 0;
    }

    private static string? Text(JsonElement element, string name)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string? Tag(JsonElement element, string name)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty("tags", out var tags) ? Text(tags, name) : null;

    private static double? Number(JsonElement element, string name)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value)
            ? value.ValueKind == JsonValueKind.Number ? value.GetDouble()
            : double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ? parsed : null
            : null;

    private static int? Integer(JsonElement element, string name) => Number(element, name) is { } value ? (int)value : null;
}
