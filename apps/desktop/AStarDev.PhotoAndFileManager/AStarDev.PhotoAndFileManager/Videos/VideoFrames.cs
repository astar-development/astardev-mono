using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Wallpaper;

namespace AStarDev.PhotoAndFileManager.Videos;

/// <summary>Grabs one frame of a video with <c>ffmpeg</c>, for its thumbnail: a second in, so it is past any fade from black, else the first frame of a shorter clip.</summary>
/// <param name="runner">Runs ffmpeg.</param>
internal sealed class VideoFrames(IProcessRunner runner)
{
    /// <summary>The program that grabs frames.</summary>
    public const string Program = "ffmpeg";

    /// <summary>Writes a frame of the video at <paramref name="path"/> to <paramref name="jpeg"/>, no wider than <paramref name="width"/> pixels.</summary>
    /// <returns><see cref="Unit"/>; or why no frame could be grabbed.</returns>
    public async Task<Result<Unit, string>> GrabAsync(string path, string jpeg, int width, CancellationToken cancellationToken)
    {
        var grabbed = await GrabAtAsync("1", path, jpeg, width, cancellationToken);
        if (grabbed is Ok<Unit, string> && File.Exists(jpeg)) return grabbed;

        grabbed = await GrabAtAsync("0", path, jpeg, width, cancellationToken);

        return grabbed is Ok<Unit, string> && !File.Exists(jpeg) ? Result.Failure<Unit, string>("ffmpeg wrote no frame.") : grabbed;
    }

    private Task<Result<Unit, string>> GrabAtAsync(string seconds, string path, string jpeg, int width, CancellationToken cancellationToken)
        => runner.RunAsync(Program, ["-v", "error", "-y", "-ss", seconds, "-i", path, "-frames:v", "1", "-vf", $"scale='min({width},iw)':-2", jpeg], cancellationToken);
}
