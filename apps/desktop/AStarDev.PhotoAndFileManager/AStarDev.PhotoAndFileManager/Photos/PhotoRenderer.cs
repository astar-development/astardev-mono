using AStarDev.FunctionalParadigm;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using SkiaSharp;

namespace AStarDev.PhotoAndFileManager.Photos;

/// <summary>
/// Decodes a photo with SkiaSharp, shrinks it to fit a square and turns it upright by its EXIF orientation.
/// A file SkiaSharp cannot decode, such as HEIC or RAW on Linux, falls back to the JPEG preview embedded in its EXIF, where MetadataExtractor finds one.
/// </summary>
internal static class PhotoRenderer
{
    /// <summary>Renders the photo at <paramref name="path"/> no larger than <paramref name="edge"/> pixels on its longer side, as WebP.</summary>
    /// <param name="path">The image file.</param>
    /// <param name="orientation">The EXIF orientation, 1 to 8; <see langword="null"/> or anything else leaves the image as stored.</param>
    /// <param name="edge">The longest side in pixels; smaller images are not enlarged.</param>
    /// <returns>The encoded image; none when the file is missing or neither it nor an embedded preview can be decoded.</returns>
    public static Option<byte[]> Render(string path, int? orientation, int edge)
    {
        if (Upright(path, orientation, edge) is not Option<SKImage>.Some upright) return Option.None<byte[]>();

        using var image = upright.Value;

        return Try.Run(() =>
            {
                using var data = image.Encode(SKEncodedImageFormat.Webp, 80);

                return data is null ? Option.None<byte[]>() : Option.Some(data.ToArray());
            })
            .Match(rendered => rendered, _ => Option.None<byte[]>());
    }

    /// <summary>Decodes the photo at <paramref name="path"/> no larger than <paramref name="edge"/> pixels on its longer side and stands it upright. The caller disposes the image.</summary>
    /// <param name="path">The image file.</param>
    /// <param name="orientation">The EXIF orientation, 1 to 8; <see langword="null"/> or anything else leaves the image as stored.</param>
    /// <param name="edge">The longest side in pixels; smaller images are not enlarged.</param>
    /// <returns>The upright image; none when the file is missing or neither it nor an embedded preview can be decoded.</returns>
    public static Option<SKImage> Upright(string path, int? orientation, int edge)
        => Try.Run(() =>
            {
                using var decoded = Decode(path, edge) ?? DecodePreview(path);
                if (decoded is null) return Option.None<SKImage>();

                using var shrunk = Shrink(decoded, edge);

                return Option.Some(Orient(shrunk, orientation));
            })
            .Match(upright => upright, _ => Option.None<SKImage>());

    private static SKBitmap? Decode(string path, int edge)
    {
        using var codec = SKCodec.Create(path);
        if (codec is null) return null;

        // JPEG decodes straight to a fraction of its size, which is much faster than decoding all of it.
        var size = codec.GetScaledDimensions(Math.Min(1f, (float)edge / Math.Max(codec.Info.Width, codec.Info.Height)));

        return SKBitmap.Decode(codec, codec.Info.WithSize(size).WithColorType(SKImageInfo.PlatformColorType).WithAlphaType(SKAlphaType.Premul));
    }

    // shortcut: reads the whole file to find the EXIF block; fine for HEIC and RAW sizes, upgrade to a seek if multi-GB files turn up.
    private static SKBitmap? DecodePreview(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var thumbnail = ImageMetadataReader.ReadMetadata(new MemoryStream(bytes)).OfType<ExifThumbnailDirectory>().FirstOrDefault();
        if (thumbnail is null || !thumbnail.TryGetInt32(ExifThumbnailDirectory.TagThumbnailOffset, out var offset) || !thumbnail.TryGetInt32(ExifThumbnailDirectory.TagThumbnailLength, out var length)) return null;

        // The offset counts from the TIFF header: the start of a TIFF-based RAW file, or just after "Exif\0\0" in HEIC and JPEG.
        var exif = bytes.AsSpan().IndexOf("Exif\0\0"u8);
        var tiff = bytes is [(byte)'I', (byte)'I', 42, 0, ..] or [(byte)'M', (byte)'M', 0, 42, ..] ? 0 : exif < 0 ? -1 : exif + 6;
        var start = (long)tiff + offset;

        return tiff < 0 || offset < 0 || length <= 0 || start + length > bytes.Length ? null : SKBitmap.Decode(bytes.AsSpan((int)start, length));
    }

    private static SKBitmap Shrink(SKBitmap bitmap, int edge)
    {
        var scale = Math.Min(1d, (double)edge / Math.Max(bitmap.Width, bitmap.Height));
        if (scale >= 1) return bitmap.Copy();

        var info = bitmap.Info.WithSize(Math.Max(1, (int)Math.Round(bitmap.Width * scale)), Math.Max(1, (int)Math.Round(bitmap.Height * scale)));

        return bitmap.Resize(info, new SKSamplingOptions(SKCubicResampler.Mitchell));
    }

    // EXIF orientation 1-8: how the stored pixels must be mirrored and turned to stand upright. 5 to 8 swap width and height.
    private static SKImage Orient(SKBitmap bitmap, int? orientation)
    {
        var (width, height) = (bitmap.Width, bitmap.Height);
        var swap = orientation is >= 5 and <= 8;
        using var surface = SKSurface.Create(new SKImageInfo(swap ? height : width, swap ? width : height, SKImageInfo.PlatformColorType, SKAlphaType.Premul));
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        switch (orientation)
        {
            case 2: canvas.Translate(width, 0); canvas.Scale(-1, 1); break;
            case 3: canvas.Translate(width, height); canvas.RotateDegrees(180); break;
            case 4: canvas.Translate(0, height); canvas.Scale(1, -1); break;
            case 5: canvas.RotateDegrees(90); canvas.Scale(1, -1); break;
            case 6: canvas.Translate(height, 0); canvas.RotateDegrees(90); break;
            case 7: canvas.Translate(height, width); canvas.RotateDegrees(90); canvas.Scale(-1, 1); break;
            case 8: canvas.Translate(0, width); canvas.RotateDegrees(270); break;
            default: break;
        }

        canvas.DrawBitmap(bitmap, 0, 0);

        return surface.Snapshot();
    }
}
