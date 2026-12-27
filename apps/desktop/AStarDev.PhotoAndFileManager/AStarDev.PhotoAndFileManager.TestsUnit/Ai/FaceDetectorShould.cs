using AStarDev.PhotoAndFileManager.Ai;
using SkiaSharp;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Ai;

public sealed class FaceDetectorShould
{
    [Fact]
    public void decode_an_anchor_into_a_box_and_landmarks_as_opencv_does()
    {
        var outputs = Empty();
        // Stride 16, row 3, column 5 of 40 columns.
        var index = (3 * 40) + 5;
        (outputs["cls_16"][index], outputs["obj_16"][index]) = (0.81f, 1f);
        float[] box = [0.5f, 0.25f, MathF.Log(2), MathF.Log(3)];
        box.CopyTo(outputs["bbox_16"], index * 4);
        float[] points = [0, 0, 1, 0, 0.5f, 0.5f, 0, 1, 1, 1];
        points.CopyTo(outputs["kps_16"], index * 10);

        var face = FaceDetector.Decode(outputs, 0.85f).ShouldHaveSingleItem();

        face.Score.ShouldBe(0.9f, 1e-5f);
        // Centre (5.5, 3.25) * 16 = (88, 52); size (2, 3) * 16 = (32, 48).
        face.Box.ShouldBe(SKRect.Create(72, 28, 32, 48));
        face.Landmarks.ShouldBe([new SKPoint(80, 48), new SKPoint(96, 48), new SKPoint(88, 56), new SKPoint(80, 64), new SKPoint(96, 64)]);
    }

    [Fact]
    public void drop_anchors_below_the_threshold()
    {
        var outputs = Empty();
        (outputs["cls_8"][0], outputs["obj_8"][0]) = (0.8f, 0.8f);

        FaceDetector.Decode(outputs, 0.85f).ShouldBeEmpty();
        FaceDetector.Decode(outputs, 0.75f).ShouldHaveSingleItem();
    }

    [Fact]
    public void keep_the_best_of_overlapping_faces()
    {
        var best = Face(SKRect.Create(0, 0, 100, 100), 0.95f);
        var overlapping = Face(SKRect.Create(10, 10, 100, 100), 0.92f);
        var apart = Face(SKRect.Create(300, 0, 100, 100), 0.91f);

        FaceDetector.Suppress([overlapping, apart, best]).ShouldBe([best, apart]);
    }

    [Fact]
    public void measure_overlap_as_intersection_over_union()
    {
        FaceDetector.Overlap(SKRect.Create(0, 0, 10, 10), SKRect.Create(0, 0, 10, 10)).ShouldBe(1f);
        FaceDetector.Overlap(SKRect.Create(0, 0, 10, 10), SKRect.Create(5, 0, 10, 10)).ShouldBe(50f / 150f, 1e-6f);
        FaceDetector.Overlap(SKRect.Create(0, 0, 10, 10), SKRect.Create(20, 0, 10, 10)).ShouldBe(0f);
    }

    private static DetectedFace Face(SKRect box, float score) => new(box, [], score);

    private static Dictionary<string, float[]> Empty()
    {
        var outputs = new Dictionary<string, float[]>();
        foreach (var stride in new[] { 8, 16, 32 })
        {
            var anchors = (640 / stride) * (640 / stride);
            (outputs[$"cls_{stride}"], outputs[$"obj_{stride}"], outputs[$"bbox_{stride}"], outputs[$"kps_{stride}"]) = (new float[anchors], new float[anchors], new float[anchors * 4], new float[anchors * 10]);
        }

        return outputs;
    }
}
