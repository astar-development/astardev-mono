using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Duplicates;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using SkiaSharp;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Duplicates;

public sealed class SharpnessShould : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("sharpness-").FullName;

    [Fact]
    public void measure_a_sharp_photo_higher_than_a_blurred_copy_of_it()
    {
        using var scene = SyntheticPhotos.Scene(7, 1600, 1200);
        using var blurred = new SKBitmap(scene.Width, scene.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(blurred))
        using (var paint = new SKPaint { ImageFilter = SKImageFilter.CreateBlur(3, 3) }) canvas.DrawBitmap(scene, 0, 0, paint);

        var sharp = Sharpness.Measure(SyntheticPhotos.Save(Path.Combine(folder, "sharp.jpg"), SyntheticPhotos.Jpeg(scene, 90))).ShouldBeOfType<Option<double>.Some>().Value;
        var soft = Sharpness.Measure(SyntheticPhotos.Save(Path.Combine(folder, "soft.jpg"), SyntheticPhotos.Jpeg(blurred, 90))).ShouldBeOfType<Option<double>.Some>().Value;

        sharp.ShouldBeGreaterThan(soft * 2);
    }

    [Fact]
    public void measure_nothing_for_a_missing_file() => Sharpness.Measure(Path.Combine(folder, "missing.jpg")).ShouldBeOfType<Option<double>.None>();

    public void Dispose() => Directory.Delete(folder, true);
}
