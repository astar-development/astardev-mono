using SkiaSharp;

namespace AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;

/// <summary>Photo-like test images drawn on the fly, so no large fixture is committed: a gradient, overlapping shapes and sensor-like noise, different for every seed.</summary>
internal static class SyntheticPhotos
{
    /// <summary>Draws scene <paramref name="seed"/> at the given size; the same seed draws the same scene at any size.</summary>
    public static SKBitmap Scene(int seed, int width, int height)
    {
        var random = new Random(seed);
        var bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Scale(width, height);
            using var sky = new SKPaint();
            sky.Shader = SKShader.CreateLinearGradient(new SKPoint(random.NextSingle(), 0), new SKPoint(random.NextSingle(), 1), [Colour(random), Colour(random), Colour(random)], SKShaderTileMode.Clamp);
            canvas.DrawRect(0, 0, 1, 1, sky);
            for (var shape = 0; shape < 14; shape++)
            {
                using var paint = new SKPaint { Color = Colour(random).WithAlpha((byte)random.Next(140, 256)), IsAntialias = true };
                var (x, y, size) = (random.NextSingle(), random.NextSingle(), 0.05f + (random.NextSingle() * 0.3f));
                if (shape % 2 == 0) canvas.DrawOval(x, y, size / 2, size * random.NextSingle(), paint);
                else canvas.DrawRect(x - (size / 2), y - (size / 2), size, size * (0.3f + random.NextSingle()), paint);
            }
        }

        AddNoise(bitmap, random);

        return bitmap;
    }

    /// <summary>Encodes <paramref name="bitmap"/> as a JPEG of the given quality.</summary>
    public static byte[] Jpeg(SKBitmap bitmap, int quality)
    {
        using var data = bitmap.Encode(SKEncodedImageFormat.Jpeg, quality);

        return data.ToArray();
    }

    /// <summary>Writes <paramref name="bytes"/> to <paramref name="path"/> and returns the path.</summary>
    public static string Save(string path, byte[] bytes)
    {
        File.WriteAllBytes(path, bytes);

        return path;
    }

    /// <summary>The image as decoded from a JPEG, resized to <paramref name="width"/> by <paramref name="height"/> and saved again as a JPEG of the given quality.</summary>
    public static byte[] ResizedJpeg(byte[] jpeg, int width, int height, int quality)
    {
        using var decoded = SKBitmap.Decode(jpeg);
        using var resized = decoded.Resize(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul), new SKSamplingOptions(SKCubicResampler.Mitchell));

        return Jpeg(resized, quality);
    }

    /// <summary>The image as decoded from a JPEG, brightened, with more contrast and a caption box in a corner, saved again as a JPEG of the given quality.</summary>
    public static byte[] EditedJpeg(byte[] jpeg, int quality)
    {
        using var decoded = SKBitmap.Decode(jpeg);
        using var edited = new SKBitmap(decoded.Width, decoded.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(edited))
        {
            // Contrast 1.15 about mid-grey, then 12 levels brighter.
            using var paint = new SKPaint();
            paint.ColorFilter = SKColorFilter.CreateColorMatrix([1.15f, 0, 0, 0, -7f / 255, 0, 1.15f, 0, 0, -7f / 255, 0, 0, 1.15f, 0, -7f / 255, 0, 0, 0, 1, 0]);
            canvas.DrawBitmap(decoded, 0, 0, paint);
            using var caption = new SKPaint { Color = SKColors.White.WithAlpha(200) };
            canvas.DrawRect(decoded.Width * 0.72f, decoded.Height * 0.88f, decoded.Width * 0.25f, decoded.Height * 0.08f, caption);
        }

        return Jpeg(edited, quality);
    }

    /// <summary>
    /// Shot <paramref name="shot"/> of a burst of scene <paramref name="seed"/>: the camera pans a little between shots and a ball crosses the frame,
    /// so neighbouring shots are alike but not the same.
    /// </summary>
    public static SKBitmap BurstShot(int seed, int shot, int width, int height)
    {
        using var scene = Scene(seed, width * 11 / 10, height * 11 / 10);
        var bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        canvas.DrawBitmap(scene, -shot * width / 60f, -shot * height / 120f);
        using var ball = new SKPaint { Color = SKColors.OrangeRed, IsAntialias = true };
        canvas.DrawCircle(width * (0.2f + (shot * 0.12f)), height * 0.6f, height * 0.08f, ball);

        return bitmap;
    }

    /// <summary>The pixels as a camera that stored them sideways would: turned a quarter anticlockwise, so EXIF orientation 6 stands them upright again.</summary>
    public static SKBitmap StoredSideways(SKBitmap upright)
    {
        var stored = new SKBitmap(upright.Height, upright.Width, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(stored);
        canvas.Translate(0, upright.Width);
        canvas.RotateDegrees(-90);
        canvas.DrawBitmap(upright, 0, 0);

        return stored;
    }

    private static SKColor Colour(Random random) => new((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256));

    private static void AddNoise(SKBitmap bitmap, Random random)
    {
        var pixels = bitmap.GetPixelSpan();
        for (var index = 0; index < pixels.Length; index++)
        {
            if (index % 4 != 3) pixels[index] = (byte)Math.Clamp(pixels[index] + random.Next(-12, 13), 0, 255);
        }
    }
}
