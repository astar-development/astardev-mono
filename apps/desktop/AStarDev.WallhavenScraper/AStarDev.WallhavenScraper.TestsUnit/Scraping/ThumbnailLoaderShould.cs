using AStarDev.WallhavenScraper.Application;
using AStarDev.WallhavenScraper.Scraping;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace AStarDev.WallhavenScraper.TestsUnit.Scraping;

public sealed class ThumbnailLoaderShould
{
    [Fact]
    public async Task GiveNothingForAFileThatIsMissingOrNotAnImage()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var folder = Directory.CreateTempSubdirectory("wallhaven-thumbnail-").FullName;
        var garbage = Path.Combine(folder, "garbage.jpg");
        await File.WriteAllTextAsync(garbage, "not an image", cancellationToken);

        (await new ThumbnailLoader().LoadAsync(Path.Combine(folder, "missing.jpg"), cancellationToken)).ShouldBeNull();
        (await new ThumbnailLoader().LoadAsync(garbage, cancellationToken)).ShouldBeNull();

        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task DecodeAtTheLargestTileWidth()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        Avalonia.Skia.SkiaPlatform.Initialize();
        var folder = Directory.CreateTempSubdirectory("wallhaven-thumbnail-").FullName;
        var wallpaper = Path.Combine(folder, "wide.png");
        using (var bitmap = new WriteableBitmap(new PixelSize(1200, 600), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul)) bitmap.Save(wallpaper, new PngBitmapEncoderOptions());

        using var thumbnail = (Bitmap?)await new ThumbnailLoader().LoadAsync(wallpaper, cancellationToken);

        thumbnail.ShouldNotBeNull().PixelSize.ShouldBe(new PixelSize(UiPreferences.MaxTileWidth, 300));
        ThumbnailLoader.Width.ShouldBe(UiPreferences.MaxTileWidth);
        Directory.Delete(folder, true);
    }
}
