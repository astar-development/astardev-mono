using AStarDev.FunctionalParadigm;

namespace AStarDev.PhotoAndFileManager.Map;

/// <summary>The map tiles kept on disk, so a place seen before shows without asking OpenStreetMap again.</summary>
internal static class TileCache
{
    /// <summary>The configuration key for the cap in bytes.</summary>
    public const string CapacityKey = "Map:TileCacheBytes";

    /// <summary>The default cap: 500 MiB.</summary>
    public const long DefaultCapacity = 500L * 1024 * 1024;

    /// <summary>Builds <c>&lt;cache home&gt;/astardev-photomanager/tiles</c>; nothing is created on disk.</summary>
    /// <param name="xdgCacheHome">The <c>XDG_CACHE_HOME</c> value. Null, empty or white space means unset.</param>
    /// <param name="homeDirectory">The user's home folder, used with <c>.cache</c> when <paramref name="xdgCacheHome"/> is unset.</param>
    public static string DefaultPath(string? xdgCacheHome, string homeDirectory)
        => Path.Combine(string.IsNullOrWhiteSpace(xdgCacheHome) ? Path.Combine(homeDirectory, ".cache") : xdgCacheHome, "astardev-photomanager", "tiles");

    /// <summary>Deletes the tiles stored longest ago until the folder holds at most <paramref name="maxBytes"/>.</summary>
    /// <param name="folder">The tile folder; a missing one is left alone.</param>
    /// <param name="maxBytes">The most the folder may hold.</param>
    /// <returns>How many tiles were deleted. A tile that cannot be deleted is skipped.</returns>
    public static int Trim(string folder, long maxBytes)
    {
        if (!Directory.Exists(folder)) return 0;

        var tiles = new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories).OrderBy(tile => tile.LastWriteTimeUtc).ToList();
        var used = tiles.Sum(tile => tile.Length);
        var deleted = 0;
        foreach (var tile in tiles.TakeWhile(_ => used > maxBytes))
        {
            var length = tile.Length;
            if (Try.Run(() => { tile.Delete(); return Unit.Instance; }) is Failure<Unit>) continue;

            used -= length;
            deleted++;
        }

        return deleted;
    }
}
