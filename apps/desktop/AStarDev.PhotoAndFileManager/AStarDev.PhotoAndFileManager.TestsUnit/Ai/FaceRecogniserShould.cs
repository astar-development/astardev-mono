using AStarDev.PhotoAndFileManager.Ai;
using SkiaSharp;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Ai;

public sealed class FaceRecogniserShould
{
    [Fact]
    public void carry_landmarks_that_are_a_turned_scaled_and_moved_template_back_onto_it()
    {
        var turn = SKMatrix.CreateRotationDegrees(30).PostConcat(SKMatrix.CreateScale(3, 3)).PostConcat(SKMatrix.CreateTranslation(400, 250));
        var landmarks = FaceRecogniser.Template.Select(turn.MapPoint).ToList();

        var transform = FaceRecogniser.SimilarityTransform(landmarks, FaceRecogniser.Template);

        landmarks.Select(transform.MapPoint).Zip(FaceRecogniser.Template).ShouldAllBe(pair => SKPoint.Distance(pair.First, pair.Second) < 0.01f);
    }

    [Fact]
    public void cut_the_face_out_upright_in_sface_square()
    {
        // A white image with a red dot where the right eye is: aligned, the dot lands on the template's right eye.
        using var bitmap = new SKBitmap(400, 400);
        bitmap.Erase(SKColors.White);
        var landmarks = FaceRecogniser.Template.Select(point => new SKPoint((point.X * 2) + 50, (point.Y * 2) + 60)).ToList();
        using (var canvas = new SKCanvas(bitmap))
        {
            using var red = new SKPaint { Color = SKColors.Red };
            canvas.DrawCircle(landmarks[0], 4, red);
        }

        using var image = SKImage.FromBitmap(bitmap);

        using var aligned = FaceRecogniser.Align(image, new DetectedFace(SKRect.Create(50, 60, 224, 224), landmarks, 1));

        (aligned.Width, aligned.Height).ShouldBe((112, 112));
        using var pixels = SKBitmap.FromImage(aligned);
        pixels.GetPixel((int)FaceRecogniser.Template[0].X, (int)FaceRecogniser.Template[0].Y).Red.ShouldBe((byte)255);
        pixels.GetPixel((int)FaceRecogniser.Template[0].X, (int)FaceRecogniser.Template[0].Y).Green.ShouldBeLessThan((byte)80);
        pixels.GetPixel(5, 5).ShouldBe(SKColors.White);
    }
}
