using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace AStarDev.WallhavenScraper.Application;

/// <summary>
/// The accent colour taken from a wallpaper, and the one place it is applied: the Fluent theme's <c>SystemAccentColor</c> resources and their Light and Dark variants.
/// Removing those resources reverts buttons, pills, sliders and progress to the theme's own accent.
/// </summary>
internal static class AccentColour
{
    private const string Key = "SystemAccentColor";

    // An image whose pixels average less colourfulness than this (of 255) is treated as colourless.
    private const double MinimumChroma = 16;

    private static readonly string[] Variants = ["Light1", "Light2", "Light3", "Dark1", "Dark2", "Dark3"];

    /// <summary>
    /// Averages the image's colour, each pixel weighted by how colourful it is, then keeps the saturation and lightness readable on the dark theme.
    /// Read it from a small decoded copy: every pixel is visited.
    /// </summary>
    /// <param name="image">The wallpaper, decoded small.</param>
    /// <returns>The accent; <see langword="null"/> when the image is too grey to have a hue, so the theme's accent stays.</returns>
    public static Color? From(Bitmap image)
    {
        using var pixels = new WriteableBitmap(image.PixelSize, image.Dpi, PixelFormat.Bgra8888, AlphaFormat.Unpremul);
        using var buffer = pixels.Lock();
        image.CopyPixels(buffer);
        var bytes = new byte[buffer.RowBytes * buffer.Size.Height];
        Marshal.Copy(buffer.Address, bytes, 0, bytes.Length);

        double red = 0, green = 0, blue = 0, weight = 0;
        for (var row = 0; row < buffer.Size.Height; row++)
        {
            for (var index = row * buffer.RowBytes; index < (row * buffer.RowBytes) + (buffer.Size.Width * 4); index += 4)
            {
                var (b, g, r) = (bytes[index], bytes[index + 1], bytes[index + 2]);
                double chroma = Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
                (red, green, blue, weight) = (red + (r * chroma), green + (g * chroma), blue + (b * chroma), weight + chroma);
            }
        }

        if (weight < MinimumChroma * buffer.Size.Width * buffer.Size.Height) return null;

        var average = Color.FromRgb((byte)(red / weight), (byte)(green / weight), (byte)(blue / weight)).ToHsl();

        return new HslColor(1, average.H, Math.Clamp(average.S, 0.45, 0.85), Math.Clamp(average.L, 0.45, 0.6)).ToRgb();
    }

    /// <summary>Sets the accent resources from <paramref name="accent"/>, or removes them so the theme's accent returns.</summary>
    /// <param name="resources">The application's resources, which override the theme's.</param>
    /// <param name="accent">The wallpaper's accent; <see langword="null"/> for the theme default.</param>
    public static void Apply(IResourceDictionary resources, Color? accent)
    {
        if (accent is not { } colour)
        {
            _ = resources.Remove(Key);
            foreach (var variant in Variants) _ = resources.Remove(Key + variant);
            return;
        }

        var hsl = colour.ToHsl();
        resources[Key] = colour;
        for (var step = 1; step <= 3; step++)
        {
            resources[$"{Key}Light{step}"] = new HslColor(1, hsl.H, hsl.S, Math.Min(hsl.L + (step * 0.1), 0.95)).ToRgb();
            resources[$"{Key}Dark{step}"] = new HslColor(1, hsl.H, hsl.S, Math.Max(hsl.L - (step * 0.1), 0.05)).ToRgb();
        }
    }
}
