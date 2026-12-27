using AStarDev.PhotoAndFileManager.Map;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Map;

public sealed class TileCacheShould : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("tiles-").FullName;

    [Fact]
    public void remove_the_least_recently_used_tiles_until_the_cache_fits()
    {
        var oldest = Tile("3/1/1.png", 400, DateTime.UtcNow.AddDays(-3));
        var older = Tile("3/1/2.png", 400, DateTime.UtcNow.AddDays(-2));
        var newest = Tile("4/2/2.png", 400, DateTime.UtcNow.AddDays(-1));

        TileCache.Trim(folder, maxBytes: 900).ShouldBe(1);

        (File.Exists(oldest), File.Exists(older), File.Exists(newest)).ShouldBe((false, true, true));
    }

    [Fact]
    public void leave_a_cache_that_fits_and_a_missing_folder_alone()
    {
        var tile = Tile("3/1/1.png", 400, DateTime.UtcNow);

        TileCache.Trim(folder, maxBytes: 400).ShouldBe(0);
        TileCache.Trim(Path.Combine(folder, "missing"), maxBytes: 0).ShouldBe(0);
        File.Exists(tile).ShouldBeTrue();
    }

    [Theory]
    [InlineData("/home/me/.cache-custom", "/home/me", "/home/me/.cache-custom/astardev-photomanager/tiles")]
    [InlineData(null, "/home/me", "/home/me/.cache/astardev-photomanager/tiles")]
    [InlineData("", "/home/me", "/home/me/.cache/astardev-photomanager/tiles")]
    public void live_under_the_xdg_cache_folder(string? cacheHome, string home, string expected) => TileCache.DefaultPath(cacheHome, home).ShouldBe(expected);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private string Tile(string relative, int bytes, DateTime used)
    {
        var path = Path.Combine(folder, relative);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[bytes]);
        File.SetLastWriteTimeUtc(path, used);
        File.SetLastAccessTimeUtc(path, used);

        return path;
    }
}
