using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SkiaSharp;

namespace AStarDev.PhotoAndFileManager.Ai;

/// <summary>
/// Turns a face into an SFace embedding: turns, scales and moves the photo so the face's five landmarks sit where SFace expects them in a 112-pixel square,
/// as OpenCV's <c>FaceRecognizerSF.alignCrop</c> does, then runs SFace. Faces of the same person have close embeddings.
/// </summary>
internal static class FaceRecogniser
{
    /// <summary>The square SFace looks at, in pixels.</summary>
    public const int Size = 112;

    /// <summary>Where SFace expects the right eye, left eye, nose tip, right and left mouth corners in its square, from OpenCV.</summary>
    public static readonly IReadOnlyList<SKPoint> Template =
        [new(38.2946f, 51.6963f), new(73.5318f, 51.5014f), new(56.0252f, 71.7366f), new(41.5493f, 92.3655f), new(70.7299f, 92.2041f)];

    /// <summary>
    /// The rotation, uniform scale and move that best carries <paramref name="from"/> onto <paramref name="to"/> in the least-squares sense (Umeyama's method in two dimensions).
    /// </summary>
    public static SKMatrix SimilarityTransform(IReadOnlyList<SKPoint> from, IReadOnlyList<SKPoint> to)
    {
        var (fromX, fromY) = (from.Average(point => point.X), from.Average(point => point.Y));
        var (toX, toY) = (to.Average(point => point.X), to.Average(point => point.Y));
        double cosine = 0, sine = 0, spread = 0;
        for (var index = 0; index < from.Count; index++)
        {
            var (ax, ay, bx, by) = (from[index].X - fromX, from[index].Y - fromY, to[index].X - toX, to[index].Y - toY);
            cosine += (ax * bx) + (ay * by);
            sine += (ax * by) - (ay * bx);
            spread += (ax * ax) + (ay * ay);
        }

        var (a, b) = ((float)(cosine / spread), (float)(sine / spread));

        return new SKMatrix(a, -b, toX - ((a * fromX) - (b * fromY)), b, a, toY - ((b * fromX) + (a * fromY)), 0, 0, 1);
    }

    /// <summary>Cuts <paramref name="face"/> out of <paramref name="image"/>, upright and in SFace's square. The caller disposes the image.</summary>
    public static SKImage Align(SKImage image, DetectedFace face)
    {
        using var surface = SKSurface.Create(new SKImageInfo(Size, Size, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        surface.Canvas.Clear(SKColors.Black);
        surface.Canvas.SetMatrix(SimilarityTransform(face.Landmarks, Template));
        surface.Canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));

        return surface.Snapshot();
    }

    /// <summary>The unit-length embedding of an aligned face.</summary>
    /// <param name="session">SFace's session.</param>
    /// <param name="aligned">The face from <see cref="Align"/>.</param>
    public static float[] Embed(InferenceSession session, SKImage aligned)
    {
        using var results = session.Run([NamedOnnxValue.CreateFromTensor("data", Pixels(aligned))]);

        return Embedding.Normalise([.. results.First().AsEnumerable<float>()]);
    }

    // SFace takes RGB values from 0 to 255.
    private static DenseTensor<float> Pixels(SKImage aligned)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(Size, Size, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        _ = aligned.ReadPixels(bitmap.PeekPixels());
        var tensor = new DenseTensor<float>([1, 3, Size, Size]);
        var pixels = bitmap.GetPixelSpan();
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                var offset = ((y * Size) + x) * 4;
                (tensor[0, 0, y, x], tensor[0, 1, y, x], tensor[0, 2, y, x]) = (pixels[offset], pixels[offset + 1], pixels[offset + 2]);
            }
        }

        return tensor;
    }
}
