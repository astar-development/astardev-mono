using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Photos;
using SkiaSharp;

namespace AStarDev.PhotoAndFileManager.Duplicates;

/// <summary>
/// Measures how sharp a photo is: the variance of the Laplacian of its grey levels, decoded through <see cref="PhotoRenderer"/> at <see cref="EdgePixels"/>.
/// Blur flattens edges, so a blurred shot scores lower than a sharp shot of the same scene. Scores compare only between photos measured the same way.
/// </summary>
internal static class Sharpness
{
    /// <summary>The longer side the photo is decoded at before it is measured.</summary>
    public const int EdgePixels = 1024;

    /// <summary>The variance of the Laplacian of the photo at <paramref name="path"/>.</summary>
    /// <param name="path">The image file.</param>
    /// <returns>The variance; none when the file is missing or cannot be decoded.</returns>
    public static Option<double> Measure(string path)
    {
        if (PhotoRenderer.Upright(path, null, EdgePixels) is not Option<SKImage>.Some decoded) return Option.None<double>();

        using var image = decoded.Value;

        return Measure(image);
    }

    /// <summary>The variance of the Laplacian of <paramref name="image"/>, such as a face cut out of a photo.</summary>
    /// <returns>The variance; none when the image cannot be read.</returns>
    public static Option<double> Measure(SKImage image)
        => Try.Run(() =>
        {
            var (width, height) = (image.Width, image.Height);
            using var grey = new SKBitmap(new SKImageInfo(width, height, SKColorType.Gray8, SKAlphaType.Opaque));
            if (!image.ReadPixels(grey.PeekPixels())) return Option.None<double>();

            var pixels = grey.GetPixelSpan();
            var rowBytes = grey.RowBytes;
            double sum = 0, squares = 0;
            for (var y = 1; y < height - 1; y++)
            {
                for (var x = 1; x < width - 1; x++)
                {
                    var at = (y * rowBytes) + x;
                    double laplacian = pixels[at - rowBytes] + pixels[at + rowBytes] + pixels[at - 1] + pixels[at + 1] - (4 * pixels[at]);
                    sum += laplacian;
                    squares += laplacian * laplacian;
                }
            }

            var count = (double)Math.Max(1, (width - 2) * (height - 2));
            var mean = sum / count;

            return Option.Some((squares / count) - (mean * mean));
        }).Match(variance => variance, _ => Option.None<double>());
}
