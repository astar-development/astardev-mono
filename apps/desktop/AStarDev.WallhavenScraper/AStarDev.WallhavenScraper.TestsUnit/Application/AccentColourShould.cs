using System.Runtime.InteropServices;
using AStarDev.WallhavenScraper.Application;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace AStarDev.WallhavenScraper.TestsUnit.Application;

public sealed class AccentColourShould
{
    [Fact]
    public void TakeARedHueFromAMostlyRedImage()
    {
        using var image = Image(Enumerable.Repeat(Colors.Red, 90).Concat(Enumerable.Repeat(Colors.Blue, 10)));

        var accent = AccentColour.From(image).ShouldNotBeNull().ToHsl();

        (accent.H < 20 || accent.H > 340).ShouldBeTrue($"hue {accent.H}");
        accent.L.ShouldBeInRange(0.4, 0.65);
    }

    [Fact]
    public void KeepTheThemeDefaultForAGreyImage()
    {
        using var image = Image(Enumerable.Repeat(Colors.Gray, 100));

        AccentColour.From(image).ShouldBeNull();
    }

    [Fact]
    public void RevertToTheThemeDefaultInOnePlace()
    {
        var resources = new ResourceDictionary();

        AccentColour.Apply(resources, Colors.Teal);
        resources["SystemAccentColor"].ShouldBe(Colors.Teal);
        resources.Keys.Count.ShouldBe(7);
        AccentColour.Apply(resources, null);

        resources.ShouldBeEmpty();
    }

    private static WriteableBitmap Image(IEnumerable<Color> pixels)
    {
        Avalonia.Skia.SkiaPlatform.Initialize();
        var bytes = pixels.SelectMany(colour => new[] { colour.B, colour.G, colour.R, colour.A }).ToArray();
        var image = new WriteableBitmap(new PixelSize(10, 10), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var buffer = image.Lock();
        for (var row = 0; row < 10; row++) Marshal.Copy(bytes, row * 40, buffer.Address + (row * buffer.RowBytes), 40);

        return image;
    }
}
