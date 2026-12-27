using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Ai;
using AStarDev.PhotoAndFileManager.Photos;
using SkiaSharp;

namespace AStarDev.PhotoAndFileManager.People;

/// <summary>Cuts a face out of its photo for the people screen: a square around the face's box with some room around it.</summary>
internal static class FaceCrop
{
    /// <summary>The crop's side in pixels.</summary>
    public const int Size = 128;

    /// <summary>Renders the face as an encoded square image.</summary>
    /// <returns>The image; none when the photo cannot be decoded.</returns>
    public static Option<byte[]> Render(FaceSummary face)
    {
        if (PhotoRenderer.Upright(face.Path, face.Orientation, FaceWorker.DecodeEdge) is not Option<SKImage>.Some upright) return Option.None<byte[]>();

        using var image = upright.Value;

        return Try.Run(() =>
            {
                var (left, top, width, height) = face.Box;
                var side = Math.Max(width * image.Width, height * image.Height) * 1.5f;
                var (centreX, centreY) = ((left + (width / 2)) * image.Width, (top + (height / 2)) * image.Height);
                using var surface = SKSurface.Create(new SKImageInfo(Size, Size));
                surface.Canvas.Clear(SKColors.Black);
                using var paint = new SKPaint();
                surface.Canvas.DrawImage(image, SKRect.Create(centreX - (side / 2), centreY - (side / 2), side, side), SKRect.Create(Size, Size), new SKSamplingOptions(SKCubicResampler.Mitchell), paint);
                using var data = surface.Snapshot().Encode(SKEncodedImageFormat.Webp, 85);

                return data is null ? Option.None<byte[]>() : Option.Some(data.ToArray());
            })
            .Match(rendered => rendered, _ => Option.None<byte[]>());
    }
}
