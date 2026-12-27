using System.Numerics;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Photos;
using SkiaSharp;

namespace AStarDev.PhotoAndFileManager.PhotoIndex;

/// <summary>A photo's two 64-bit perceptual hashes: near-identical images, such as a resized or recompressed copy, differ in few bits.</summary>
/// <param name="DHash">The difference hash: whether each of 8 by 8 cells is brighter than its left neighbour.</param>
/// <param name="PHash">The DCT hash: whether each of the 8 by 8 lowest frequencies of the 32 by 32 greyscale image is above their median.</param>
internal sealed record PerceptualHashes(long DHash, long PHash);

/// <summary>
/// Computes a photo's dHash and pHash with SkiaSharp, after standing it upright by its EXIF orientation, and compares hashes.
/// SVG, ICO and animated GIF files are skipped. HEIC and RAW files are hashed from their embedded JPEG preview; without one they are skipped, as SkiaSharp cannot decode them here.
/// </summary>
internal static class PerceptualHash
{
    /// <summary>The version of the hashing; bump it when the algorithm changes, and every photo hashed by an older version is hashed again.</summary>
    public const int Version = 1;

    /// <summary>The default number of differing bits, of 64, within which two photos count as similar.</summary>
    public const int DefaultSimilarityThreshold = 8;

    // Large enough to average out noise and JPEG blocks, small enough that a JPEG decodes at an eighth of its size.
    private const int DecodeEdge = 256;
    private const int DctSize = 32;
    private const int HashSize = 8;

    private static readonly Dictionary<string, string> NeverHashed = new(StringComparer.OrdinalIgnoreCase) { [".svg"] = "SVG", [".svgz"] = "SVG", [".ico"] = "ICO" };

    // Formats SkiaSharp cannot decode on Linux, so only an embedded preview can be hashed. The RAW extensions are those CloudSync counts as images.
    private static readonly HashSet<string> PreviewOnly = new(StringComparer.OrdinalIgnoreCase)
    {
        ".heic", ".heif", ".raw", ".dng", ".cr2", ".cr3", ".nef", ".nrw", ".arw", ".srf", ".sr2", ".orf", ".rw2", ".raf", ".pef", ".srw", ".x3f"
    };

    // Cosines[frequency, position] of the DCT-II over DctSize samples; only the lowest HashSize frequencies are needed.
    private static readonly double[,] Cosines = BuildCosines();

    /// <summary>How many bits two hashes differ in, 0 to 64.</summary>
    public static int Distance(long first, long second) => BitOperations.PopCount((ulong)(first ^ second));

    /// <summary>Hashes the photo at <paramref name="path"/>.</summary>
    /// <param name="path">The image file.</param>
    /// <param name="orientation">The EXIF orientation, 1 to 8, applied before hashing; <see langword="null"/> leaves the image as stored.</param>
    /// <returns>The hashes; or why the file was skipped or could not be hashed.</returns>
    public static Result<PerceptualHashes, PhotoNotProcessed> Compute(string path, int? orientation)
    {
        var extension = Path.GetExtension(path);
        if (NeverHashed.TryGetValue(extension, out var kind)) return Skipped($"{kind} files are not hashed.");
        if (!File.Exists(path)) return new PhotoNotProcessed(ProcessingState.Failed, "The file is not on disk.");
        if (extension.Equals(".gif", StringComparison.OrdinalIgnoreCase) && IsAnimated(path)) return Skipped("Animated GIF files are not hashed.");
        if (PhotoRenderer.Upright(path, orientation, DecodeEdge) is not Option<SKImage>.Some upright)
        {
            return PreviewOnly.Contains(extension)
                ? Skipped("Similarity is unavailable for this file: it cannot be decoded here and has no embedded preview.")
                : new PhotoNotProcessed(ProcessingState.Failed, "The file could not be decoded.");
        }

        using var image = upright.Value;

        return Try.Run(() => Hash(image)).Match(
            hashes => (Result<PerceptualHashes, PhotoNotProcessed>)hashes,
            exception => new PhotoNotProcessed(ProcessingState.Failed, exception.Message));
    }

    private static Result<PerceptualHashes, PhotoNotProcessed> Skipped(string reason) => new PhotoNotProcessed(ProcessingState.Skipped, reason);

    private static bool IsAnimated(string path)
    {
        using var codec = SKCodec.Create(path);

        return codec?.FrameCount > 1;
    }

    private static PerceptualHashes Hash(SKImage image)
    {
        using var grey = new SKBitmap(new SKImageInfo(image.Width, image.Height, SKColorType.Gray8, SKAlphaType.Opaque));
        if (!image.ReadPixels(grey.PeekPixels())) throw new InvalidOperationException("The image could not be turned grey.");

        var pixels = grey.GetPixelSpan();

        return new PerceptualHashes(
            DifferenceHash(Average(pixels, grey.RowBytes, grey.Width, grey.Height, HashSize + 1, HashSize)),
            DctHash(Average(pixels, grey.RowBytes, grey.Width, grey.Height, DctSize, DctSize)));
    }

    // Each cell of row r is compared with the one to its left: bit r*8+c is set when cell c+1 is brighter than cell c.
    private static long DifferenceHash(double[] cells)
    {
        var bits = 0L;
        for (var row = 0; row < HashSize; row++)
        {
            for (var column = 0; column < HashSize; column++)
            {
                if (cells[(row * (HashSize + 1)) + column + 1] > cells[(row * (HashSize + 1)) + column]) bits |= 1L << ((row * HashSize) + column);
            }
        }

        return bits;
    }

    // A separable DCT-II of the 32 by 32 image, keeping the 8 by 8 lowest frequencies; bit v*8+u is set when frequency (u, v) is above their median.
    private static long DctHash(double[] pixels)
    {
        var rows = new double[DctSize * HashSize];
        for (var y = 0; y < DctSize; y++)
        {
            for (var u = 0; u < HashSize; u++)
            {
                var sum = 0d;
                for (var x = 0; x < DctSize; x++) sum += pixels[(y * DctSize) + x] * Cosines[u, x];
                rows[(y * HashSize) + u] = sum;
            }
        }

        var frequencies = new double[HashSize * HashSize];
        for (var v = 0; v < HashSize; v++)
        {
            for (var u = 0; u < HashSize; u++)
            {
                var sum = 0d;
                for (var y = 0; y < DctSize; y++) sum += rows[(y * HashSize) + u] * Cosines[v, y];
                frequencies[(v * HashSize) + u] = sum;
            }
        }

        var sorted = frequencies.Order().ToArray();
        var median = (sorted[(sorted.Length / 2) - 1] + sorted[sorted.Length / 2]) / 2;
        var bits = 0L;
        for (var index = 0; index < frequencies.Length; index++)
        {
            if (frequencies[index] > median) bits |= 1L << index;
        }

        return bits;
    }

    // Box-averages the image into columns by rows cells; every cell covers at least one pixel, so images smaller than the grid still hash.
    private static double[] Average(ReadOnlySpan<byte> grey, int stride, int width, int height, int columns, int rows)
    {
        var cells = new double[columns * rows];
        for (var row = 0; row < rows; row++)
        {
            var (top, bottom) = Span(row, rows, height);
            for (var column = 0; column < columns; column++)
            {
                var (left, right) = Span(column, columns, width);
                var sum = 0L;
                for (var y = top; y < bottom; y++)
                {
                    for (var x = left; x < right; x++) sum += grey[(y * stride) + x];
                }

                cells[(row * columns) + column] = (double)sum / ((bottom - top) * (right - left));
            }
        }

        return cells;
    }

    private static (int Start, int End) Span(int index, int count, int length)
    {
        var start = index * length / count;

        return (start, Math.Max(start + 1, (index + 1) * length / count));
    }

    private static double[,] BuildCosines()
    {
        var cosines = new double[HashSize, DctSize];
        for (var frequency = 0; frequency < HashSize; frequency++)
        {
            for (var position = 0; position < DctSize; position++) cosines[frequency, position] = Math.Cos(((2 * position) + 1) * frequency * Math.PI / (2 * DctSize));
        }

        return cosines;
    }
}
