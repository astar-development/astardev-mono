using AStarDev.FunctionalParadigm;
using SkiaSharp;

namespace AStarDev.PhotoAndFileManager.Cleanup;

/// <summary>How much of a photo is nearly black and how much nearly white, as fractions of its pixels.</summary>
/// <param name="Dark">The share of pixels at or below <see cref="Exposure.DarkLevel"/>.</param>
/// <param name="Bright">The share of pixels at or above <see cref="Exposure.BrightLevel"/>.</param>
internal sealed record ExposureShares(float Dark, float Bright);

/// <summary>Measures a photo's exposure: a lens cap shot is nearly all black and a blown-out shot nearly all white.</summary>
internal static class Exposure
{
    /// <summary>The grey level, 0 to 255, at or below which a pixel counts as nearly black.</summary>
    public const byte DarkLevel = 16;

    /// <summary>The grey level, 0 to 255, at or above which a pixel counts as nearly white.</summary>
    public const byte BrightLevel = 240;

    /// <summary>The shares of nearly black and nearly white pixels in <paramref name="image"/>.</summary>
    /// <returns>The shares; none when the image cannot be read.</returns>
    public static Option<ExposureShares> Measure(SKImage image)
        => Try.Run(() =>
        {
            using var grey = new SKBitmap(new SKImageInfo(image.Width, image.Height, SKColorType.Gray8, SKAlphaType.Opaque));
            if (!image.ReadPixels(grey.PeekPixels())) return Option.None<ExposureShares>();

            var pixels = grey.GetPixelSpan();
            var (dark, bright) = (0, 0);
            for (var y = 0; y < image.Height; y++)
            {
                foreach (var level in pixels.Slice(y * grey.RowBytes, image.Width))
                {
                    if (level <= DarkLevel) dark++;
                    else if (level >= BrightLevel) bright++;
                }
            }

            var count = (float)Math.Max(1, image.Width * image.Height);

            return Option.Some(new ExposureShares(dark / count, bright / count));
        }).Match(shares => shares, _ => Option.None<ExposureShares>());
}
