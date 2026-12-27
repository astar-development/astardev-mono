namespace AStarDev.PhotoAndFileManager.Contracts;

/// <summary>Where the photo and file manager listens for requests from other programs.</summary>
public static class PhotoManagerSocket
{
    /// <summary>The configuration key that overrides the socket path, for the photo and file manager and for the programs that call it.</summary>
    public const string PathKey = "PhotoManager:SocketPath";

    /// <summary>The socket: <paramref name="configured"/> when set, else <c>$XDG_RUNTIME_DIR/astardev-photomanager/photomanager.sock</c>, with <c>/tmp/{user}</c> in place of a missing <c>XDG_RUNTIME_DIR</c>.</summary>
    /// <param name="configured">The value of <see cref="PathKey"/>.</param>
    /// <param name="xdgRuntimeDir">The <c>XDG_RUNTIME_DIR</c> value.</param>
    public static string PathFor(string? configured, string? xdgRuntimeDir)
        => configured is { Length: > 0 }
            ? configured
            : Path.Combine(string.IsNullOrWhiteSpace(xdgRuntimeDir) ? Path.Combine(Path.GetTempPath(), Environment.UserName) : xdgRuntimeDir, "astardev-photomanager", "photomanager.sock");
}
