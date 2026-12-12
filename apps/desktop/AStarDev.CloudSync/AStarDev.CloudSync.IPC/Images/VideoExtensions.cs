namespace AStarDev.CloudSync.IPC;

/// <summary>The extensions that mark a file as a video, in lower case and without the dot: what <see cref="ListImageFiles.IncludeVideos"/> adds to the listing.</summary>
public static class VideoExtensions
{
    /// <summary>Every video extension.</summary>
    public static IReadOnlyList<string> All { get; } = ["mp4", "m4v", "mov", "qt", "avi", "mkv", "webm", "wmv", "mpg", "mpeg", "mts", "m2ts", "3gp", "3g2", "flv", "ogv"];

    /// <summary>Whether <paramref name="path"/> names a video by its extension.</summary>
    /// <param name="path">A file name or path.</param>
    public static bool IsVideo(string path) => Path.GetExtension(path) is { Length: > 1 } extension && All.Contains(extension[1..].ToLowerInvariant());
}
