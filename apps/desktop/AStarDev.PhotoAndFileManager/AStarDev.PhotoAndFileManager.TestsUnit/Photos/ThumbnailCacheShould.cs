using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Photos;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Microsoft.Extensions.Time.Testing;
using SkiaSharp;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Photos;

public sealed class ThumbnailCacheShould : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), $"thumbnails-{Guid.NewGuid():N}");
    private readonly FakeTimeProvider time = new(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero));

    public ThumbnailCacheShould() => Directory.CreateDirectory(folder);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task make_a_videos_thumbnail_from_a_frame_ffmpeg_grabs()
    {
        var frame = Image("frame.png", 640, 360);
        var runner = new AStarDev.PhotoAndFileManager.TestsUnit.Wallpaper.FakeProcessRunner
        {
            Respond = (_, arguments) =>
            {
                File.Copy(frame, arguments[^1], true);

                return AStarDev.FunctionalParadigm.Result.Success<string, string>(string.Empty);
            }
        };
        var cache = new ThumbnailCache(Path.Combine(folder, "videos"), long.MaxValue, TimeProvider.System, new AStarDev.PhotoAndFileManager.Videos.VideoFrames(runner));

        var made = Made(await cache.GetAsync(Guid.NewGuid(), "hash", "/home/ada/Videos/surf.mp4", null, Token));

        File.Exists(made).ShouldBeTrue();
        var (program, arguments) = runner.Runs.ShouldHaveSingleItem();
        program.ShouldBe("ffmpeg");
        arguments.ShouldContain("/home/ada/Videos/surf.mp4");
        File.Exists(arguments[^1]).ShouldBeFalse();
    }

    [Fact]
    public async Task show_a_placeholder_for_a_video_without_ffmpeg()
    {
        var runner = new AStarDev.PhotoAndFileManager.TestsUnit.Wallpaper.FakeProcessRunner { FailWith = "No such file or directory" };
        var cache = new ThumbnailCache(Path.Combine(folder, "videos"), long.MaxValue, TimeProvider.System, new AStarDev.PhotoAndFileManager.Videos.VideoFrames(runner));

        (await cache.GetAsync(Guid.NewGuid(), "hash", "/home/ada/Videos/surf.mp4", null, Token)).ShouldBe(AStarDev.FunctionalParadigm.Option.None<string>());
    }

    [Fact]
    public void live_in_the_xdg_cache_folder_or_under_the_home_folder()
    {
        ThumbnailCache.DefaultFolder("/xdg/cache", "/home/me").ShouldBe(Path.Combine("/xdg/cache", "astardev-photomanager", "thumbs"));
        ThumbnailCache.DefaultFolder(" ", "/home/me").ShouldBe(Path.Combine("/home/me", ".cache", "astardev-photomanager", "thumbs"));
    }

    [Fact]
    public async Task make_a_thumbnail_that_fits_the_edge_once_and_reuse_it()
    {
        var source = Image("large.png", 600, 300);
        var item = Guid.NewGuid();
        var cache = Cache();

        var first = Made(await cache.GetAsync(item, "hash", source, null, Token));
        var made = Size(first);
        File.Delete(source);
        var again = Made(await cache.GetAsync(item, "hash", source, null, Token));

        made.ShouldBe((ThumbnailCache.EdgePixels, ThumbnailCache.EdgePixels / 2));
        again.ShouldBe(first);
    }

    [Fact]
    public async Task make_a_new_thumbnail_when_the_photo_hash_changes()
    {
        var source = Image("photo.png", 40, 20);
        var item = Guid.NewGuid();
        var cache = Cache();

        var before = Made(await cache.GetAsync(item, "old+hash/==", source, null, Token));
        var after = Made(await cache.GetAsync(item, "new+hash/==", source, null, Token));

        after.ShouldNotBe(before);
        File.Exists(after).ShouldBeTrue();
        Path.GetFileName(after).ShouldStartWith(item.ToString("N"));
    }

    [Fact]
    public async Task evict_the_least_recently_used_thumbnails_when_over_the_cap()
    {
        var source = Image("photo.png", 40, 20);
        var one = new FileInfo(Made(await new ThumbnailCache(Path.Combine(folder, "measure"), long.MaxValue, time).GetAsync(Guid.NewGuid(), "h", source, null, Token))).Length;
        var cache = Cache(one * 5 / 2);
        var (a, b, c) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        var pathA = Made(await cache.GetAsync(a, "h", source, null, Token));
        time.Advance(TimeSpan.FromMinutes(1));
        var pathB = Made(await cache.GetAsync(b, "h", source, null, Token));
        time.Advance(TimeSpan.FromMinutes(1));
        _ = await cache.GetAsync(a, "h", source, null, Token);
        time.Advance(TimeSpan.FromMinutes(1));
        var pathC = Made(await cache.GetAsync(c, "h", source, null, Token));

        (File.Exists(pathA), File.Exists(pathB), File.Exists(pathC)).ShouldBe((true, false, true));
    }

    [Fact]
    public async Task turn_the_thumbnail_by_the_exif_orientation()
    {
        var source = Image("left-red.png", 40, 20, leftRed: true);
        var cache = Cache();

        var upright = Made(await cache.GetAsync(Guid.NewGuid(), "h", source, 1, Token));
        var turned = Made(await cache.GetAsync(Guid.NewGuid(), "h", source, 6, Token));

        Size(upright).ShouldBe((40, 20));
        using var bitmap = SKBitmap.Decode(turned);
        (bitmap.Width, bitmap.Height).ShouldBe((20, 40));
        IsRed(bitmap.GetPixel(10, 5)).ShouldBeTrue();
        IsRed(bitmap.GetPixel(10, 35)).ShouldBeFalse();
    }

    [Theory]
    [InlineData("vector.svg")]
    [InlineData("header.heic")]
    public async Task give_a_placeholder_for_files_it_cannot_decode(string fixture)
        => (await Cache().GetAsync(Guid.NewGuid(), "h", PhotoMetadataReaderShould.Fixture(fixture), null, Token)).ShouldBeOfType<Option<string>.None>();

    [Fact]
    public async Task give_a_placeholder_for_a_broken_or_missing_file()
    {
        var broken = Path.Combine(folder, "broken.jpg");
        await File.WriteAllTextAsync(broken, "not an image", Token);
        var cache = Cache();

        (await cache.GetAsync(Guid.NewGuid(), "h", broken, null, Token)).ShouldBeOfType<Option<string>.None>();
        (await cache.GetAsync(Guid.NewGuid(), "h", Path.Combine(folder, "gone.jpg"), null, Token)).ShouldBeOfType<Option<string>.None>();
    }

    [Fact]
    public async Task use_the_embedded_jpeg_preview_of_a_raw_file()
    {
        var raw = Path.Combine(folder, "camera.dng");
        await File.WriteAllBytesAsync(raw, TiffWithThumbnail(await File.ReadAllBytesAsync(PhotoMetadataReaderShould.Fixture("full-exif.jpg"), Token)), Token);

        var thumbnail = Made(await Cache().GetAsync(Guid.NewGuid(), "h", raw, null, Token));

        Size(thumbnail).ShouldBe((16, 8));
    }

    public void Dispose() => Directory.Delete(folder, true);

    private ThumbnailCache Cache(long capacity = long.MaxValue) => new(Path.Combine(folder, "thumbs"), capacity, time);

    private static string Made(Option<string> thumbnail) => thumbnail.ShouldBeOfType<Option<string>.Some>().Value;

    private static (int Width, int Height) Size(string path)
    {
        using var bitmap = SKBitmap.Decode(path);

        return (bitmap.Width, bitmap.Height);
    }

    private static bool IsRed(SKColor colour) => colour.Red > 200 && colour.Blue < 60;

    private string Image(string name, int width, int height, bool leftRed = false)
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Blue);
            if (leftRed) canvas.DrawRect(0, 0, width / 2f, height, new SKPaint { Color = SKColors.Red });
        }

        var path = Path.Combine(folder, name);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());

        return path;
    }

    // A little-endian TIFF, as RAW files are, whose second IFD points at a JPEG thumbnail; Skia cannot decode TIFF.
    internal static byte[] TiffWithThumbnail(byte[] jpeg)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("II"u8);
        writer.Write((ushort)42);
        writer.Write(8u);
        writer.Write((ushort)1);
        Entry(writer, 0x0100, 3, 1);
        writer.Write(26u);
        writer.Write((ushort)3);
        Entry(writer, 0x0103, 3, 6);
        Entry(writer, 0x0201, 4, 68);
        Entry(writer, 0x0202, 4, (uint)jpeg.Length);
        writer.Write(0u);
        writer.Write(jpeg);

        return stream.ToArray();
    }

    private static void Entry(BinaryWriter writer, ushort tag, ushort type, uint value)
    {
        writer.Write(tag);
        writer.Write(type);
        writer.Write(1u);
        if (type == 3)
        {
            writer.Write((ushort)value);
            writer.Write((ushort)0);
        }
        else
        {
            writer.Write(value);
        }
    }
}
