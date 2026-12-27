using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SkiaSharp;

namespace AStarDev.PhotoAndFileManager.Ai;

/// <summary>A face YuNet found, in the pixels of the image it looked at.</summary>
/// <param name="Box">Where the face is.</param>
/// <param name="Landmarks">The right eye, left eye, nose tip, right and left mouth corners, as seen by the camera.</param>
/// <param name="Score">How sure YuNet is that it is a face, 0 to 1.</param>
internal sealed record DetectedFace(SKRect Box, IReadOnlyList<SKPoint> Landmarks, float Score);

/// <summary>
/// Finds faces with YuNet: draws the photo into YuNet's 640-pixel square, runs it, decodes its three strides of anchors as OpenCV's <c>FaceDetectorYN</c> does,
/// and keeps the best of overlapping boxes.
/// </summary>
internal static class FaceDetector
{
    /// <summary>The square YuNet looks at, in pixels.</summary>
    public const int Size = 640;

    /// <summary>How sure YuNet must be to count a face, as in OpenCV's demo.</summary>
    public const float ScoreThreshold = 0.9f;

    /// <summary>How much two boxes may overlap, as intersection over union, before the weaker is dropped.</summary>
    public const float OverlapThreshold = 0.3f;

    private static readonly int[] Strides = [8, 16, 32];

    /// <summary>The faces in <paramref name="image"/>, in its pixels, best first.</summary>
    /// <param name="session">YuNet's session.</param>
    /// <param name="image">The upright photo.</param>
    public static IReadOnlyList<DetectedFace> Detect(InferenceSession session, SKImage image)
    {
        var scale = (float)Size / Math.Max(image.Width, image.Height);
        using var results = session.Run([NamedOnnxValue.CreateFromTensor("input", Pixels(image, scale))]);
        var outputs = results.ToDictionary(result => result.Name, result => result.AsEnumerable<float>().ToArray());

        return Suppress(Decode(outputs, ScoreThreshold)).Select(face => Scaled(face, 1 / scale)).ToList();
    }

    /// <summary>Turns YuNet's raw outputs into faces in its 640-pixel square, as OpenCV's <c>FaceDetectorYN</c> does.</summary>
    /// <param name="outputs">The outputs by name: <c>cls_8</c>, <c>obj_8</c>, <c>bbox_8</c>, <c>kps_8</c> and the same for 16 and 32.</param>
    /// <param name="threshold">The lowest score kept.</param>
    public static List<DetectedFace> Decode(IReadOnlyDictionary<string, float[]> outputs, float threshold)
    {
        var faces = new List<DetectedFace>();
        foreach (var stride in Strides)
        {
            var (classes, objects, boxes, points) = (outputs[$"cls_{stride}"], outputs[$"obj_{stride}"], outputs[$"bbox_{stride}"], outputs[$"kps_{stride}"]);
            var columns = Size / stride;
            for (var index = 0; index < classes.Length; index++)
            {
                var score = MathF.Sqrt(Math.Clamp(classes[index], 0, 1) * Math.Clamp(objects[index], 0, 1));
                if (score < threshold) continue;

                var (row, column) = Math.DivRem(index, columns);
                var (centreX, centreY) = ((column + boxes[(index * 4) + 0]) * stride, (row + boxes[(index * 4) + 1]) * stride);
                var (width, height) = (MathF.Exp(boxes[(index * 4) + 2]) * stride, MathF.Exp(boxes[(index * 4) + 3]) * stride);
                var landmarks = Enumerable.Range(0, 5).Select(point => new SKPoint((points[(index * 10) + (2 * point)] + column) * stride, (points[(index * 10) + (2 * point) + 1] + row) * stride)).ToList();
                faces.Add(new DetectedFace(SKRect.Create(centreX - (width / 2), centreY - (height / 2), width, height), landmarks, score));
            }
        }

        return faces;
    }

    /// <summary>Keeps the best of each group of overlapping faces, best first.</summary>
    public static List<DetectedFace> Suppress(IEnumerable<DetectedFace> faces)
    {
        var kept = new List<DetectedFace>();
        foreach (var face in faces.OrderByDescending(face => face.Score))
        {
            if (kept.All(better => Overlap(better.Box, face.Box) <= OverlapThreshold)) kept.Add(face);
        }

        return kept;
    }

    /// <summary>The intersection over union of two boxes, 0 to 1.</summary>
    public static float Overlap(SKRect first, SKRect second)
    {
        var shared = SKRect.Intersect(first, second);
        var sharedArea = shared.IsEmpty ? 0 : shared.Width * shared.Height;
        var union = (first.Width * first.Height) + (second.Width * second.Height) - sharedArea;

        return union <= 0 ? 0 : sharedArea / union;
    }

    // YuNet takes BGR values from 0 to 255; the photo goes in the top-left corner of a black square.
    private static DenseTensor<float> Pixels(SKImage image, float scale)
    {
        using var square = new SKBitmap(new SKImageInfo(Size, Size, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        using (var canvas = new SKCanvas(square))
        {
            canvas.Clear(SKColors.Black);
            canvas.DrawImage(image, SKRect.Create(image.Width * scale, image.Height * scale), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        }

        var tensor = new DenseTensor<float>([1, 3, Size, Size]);
        var pixels = square.GetPixelSpan();
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                var offset = ((y * Size) + x) * 4;
                (tensor[0, 0, y, x], tensor[0, 1, y, x], tensor[0, 2, y, x]) = (pixels[offset + 2], pixels[offset + 1], pixels[offset]);
            }
        }

        return tensor;
    }

    private static DetectedFace Scaled(DetectedFace face, float factor)
        => new(SKRect.Create(face.Box.Left * factor, face.Box.Top * factor, face.Box.Width * factor, face.Box.Height * factor),
            [.. face.Landmarks.Select(point => new SKPoint(point.X * factor, point.Y * factor))], face.Score);
}
