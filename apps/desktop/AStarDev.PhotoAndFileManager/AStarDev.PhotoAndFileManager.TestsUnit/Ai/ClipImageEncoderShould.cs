using AStarDev.PhotoAndFileManager.Ai;
using SkiaSharp;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Ai;

public sealed class ClipImageEncoderShould
{
    [Theory]
    [InlineData(4000, 3000, 299)]
    [InlineData(3000, 4000, 299)]
    [InlineData(1000, 1000, 224)]
    [InlineData(10000, 1000, 896)]
    [InlineData(null, 1000, 448)]
    public void decode_large_enough_that_the_shorter_side_keeps_224_pixels(int? width, int? height, int edge)
        => ClipImageEncoder.DecodeEdge(width, height).ShouldBe(edge);

    [Fact]
    public void take_the_centre_square_and_normalise_each_colour_as_clip_was_trained()
    {
        // Red, white and blue thirds across a wide image: the centre square is all white.
        using var bitmap = new SKBitmap(672, 224);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.White);
            using var red = new SKPaint { Color = SKColors.Red };
            using var blue = new SKPaint { Color = SKColors.Blue };
            canvas.DrawRect(0, 0, 224, 224, red);
            canvas.DrawRect(448, 0, 224, 224, blue);
        }

        using var image = SKImage.FromBitmap(bitmap);

        var pixels = ClipImageEncoder.Pixels(image);

        pixels.Dimensions.ToArray().ShouldBe([1, 3, 224, 224]);
        pixels[0, 0, 112, 112].ShouldBe((1f - 0.48145466f) / 0.26862954f, 1e-4f);
        pixels[0, 2, 112, 112].ShouldBe((1f - 0.40821073f) / 0.27577711f, 1e-4f);
        pixels[0, 1, 112, 2].ShouldBe((1f - 0.4578275f) / 0.26130258f, 1e-2f);
    }
}
