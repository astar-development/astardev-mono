using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SkiaSharp;

namespace AStarDev.PhotoAndFileManager.Ai;

/// <summary>Turns a photo into a CLIP embedding: shrinks its shorter side to 224 pixels, takes the centre square, normalises the colours as CLIP was trained and runs the image encoder.</summary>
internal static class ClipImageEncoder
{
    /// <summary>The square CLIP looks at, in pixels.</summary>
    public const int Size = 224;

    private static readonly float[] Mean = [0.48145466f, 0.4578275f, 0.40821073f];
    private static readonly float[] Deviation = [0.26862954f, 0.26130258f, 0.27577711f];

    /// <summary>The longer side to decode a <paramref name="width"/> by <paramref name="height"/> photo at, so its shorter side still has <see cref="Size"/> pixels; at most four times that.</summary>
    /// <param name="width">The width as stored; <see langword="null"/> when unknown.</param>
    /// <param name="height">The height as stored; <see langword="null"/> when unknown.</param>
    public static int DecodeEdge(int? width, int? height)
        => width is > 0 && height is > 0 ? (int)Math.Clamp(Math.Ceiling((double)Size * Math.Max(width.Value, height.Value) / Math.Min(width.Value, height.Value)), Size, Size * 4) : Size * 2;

    /// <summary>The unit-length embedding of <paramref name="image"/>.</summary>
    /// <param name="session">The image encoder's session.</param>
    /// <param name="image">The upright photo.</param>
    public static float[] Embed(InferenceSession session, SKImage image)
    {
        using var results = session.Run([NamedOnnxValue.CreateFromTensor("pixel_values", Pixels(image))]);

        return Embedding.Normalise([.. results.First().AsEnumerable<float>()]);
    }

    /// <summary>The centre square of <paramref name="image"/> at <see cref="Size"/> pixels, as normalised RGB planes.</summary>
    public static DenseTensor<float> Pixels(SKImage image)
    {
        var scale = (float)Size / Math.Min(image.Width, image.Height);
        using var square = new SKBitmap(new SKImageInfo(Size, Size, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        using (var canvas = new SKCanvas(square))
        {
            var (width, height) = (image.Width * scale, image.Height * scale);
            canvas.DrawImage(image, SKRect.Create((Size - width) / 2, (Size - height) / 2, width, height), new SKSamplingOptions(SKCubicResampler.CatmullRom));
        }

        var tensor = new DenseTensor<float>([1, 3, Size, Size]);
        var pixels = square.GetPixelSpan();
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                var offset = ((y * Size) + x) * 4;
                for (var channel = 0; channel < 3; channel++) tensor[0, channel, y, x] = ((pixels[offset + channel] / 255f) - Mean[channel]) / Deviation[channel];
            }
        }

        return tensor;
    }
}
