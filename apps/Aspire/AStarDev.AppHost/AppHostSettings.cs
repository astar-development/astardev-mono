namespace AStarDev.AppHost;

/// <summary>The optional AppHost settings that let tests run the daemon and web UI away from the user's real socket, databases and provider.</summary>
public static class AppHostSettings
{
    /// <summary>Overrides the socket path every resource is given; <see cref="DefaultSocketPath"/> when unset.</summary>
    public const string SocketPathKey = "Ipc:SocketPath";

    /// <summary>Overrides the socket path the photo and file manager and the scraper are given; <see cref="DefaultPhotoManagerSocketPath"/> when unset.</summary>
    public const string PhotoManagerSocketPathKey = "PhotoManager:SocketPath";

    /// <summary>When <see langword="true"/>, the Avalonia UI, WallhavenScraper and PhotoAndFileManager resources are not added.</summary>
    public const string SkipDesktopAppsKey = "CloudSync:SkipDesktopApps";

    /// <summary>Settings passed to the daemon only when set: each configuration key with the environment variable it becomes.</summary>
    public static IReadOnlyDictionary<string, string> DaemonOverrides { get; } = new Dictionary<string, string>
    {
        ["Database:Path"] = "Database__Path",
        ["Telemetry:Database:Path"] = "Telemetry__Database__Path",
        ["CloudSync:Provider"] = "CloudSync__Provider",
        ["CloudSync:FakeTreeSize"] = "CloudSync__FakeTreeSize"
    };

    /// <summary>Builds <c>&lt;XDG_RUNTIME_DIR&gt;/astardev-cloudsync/daemon.sock</c>, or uses a per-user folder under the temp directory when <c>XDG_RUNTIME_DIR</c> is unset.</summary>
    /// <returns>The socket path a running daemon uses by default.</returns>
    public static string DefaultSocketPath() => RuntimePath("astardev-cloudsync", "daemon.sock");

    /// <summary>Builds <c>&lt;XDG_RUNTIME_DIR&gt;/astardev-photomanager/photomanager.sock</c>, with the same fallback as <see cref="DefaultSocketPath"/>.</summary>
    /// <returns>The socket path a running photo and file manager uses by default.</returns>
    public static string DefaultPhotoManagerSocketPath() => RuntimePath("astardev-photomanager", "photomanager.sock");

    private static string RuntimePath(string folder, string file)
        => Path.Combine(
            Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } runtimeDir ? runtimeDir : Path.Combine(Path.GetTempPath(), Environment.UserName),
            folder,
            file);
}
