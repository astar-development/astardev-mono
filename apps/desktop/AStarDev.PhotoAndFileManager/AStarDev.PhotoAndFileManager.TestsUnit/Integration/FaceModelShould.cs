using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Ai;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Photos;
using Microsoft.ML.OnnxRuntime;
using SkiaSharp;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Integration;

/// <summary>The real YuNet and SFace models on public-domain NASA photos.</summary>
public sealed class FaceModelShould
{
    [Theory]
    [InlineData("crew.jpg", 3)]
    [InlineData("armstrong.jpg", 1)]
    [InlineData("armstrong-pose.jpg", 1)]
    [InlineData("aldrin.jpg", 1)]
    [InlineData("earth.jpg", 0)]
    [InlineData("launch.jpg", 0)]
    public async Task find_every_face_worth_recognising(string photo, int faces)
        => (await FacesAsync(photo)).Count.ShouldBe(faces);

    [Fact]
    public async Task leave_out_a_face_too_blurred_to_recognise()
    {
        var (detector, recogniser) = await SessionsAsync();
        using var image = PhotoRenderer.Upright(RealModels.Fixture("armstrong.jpg"), null, FaceWorker.DecodeEdge).ShouldBeOfType<Option<SKImage>.Some>().Value;
        using var surface = SKSurface.Create(new SKImageInfo(image.Width, image.Height));
        using (var blur = new SKPaint { ImageFilter = SKImageFilter.CreateBlur(4, 4) }) surface.Canvas.DrawImage(image, 0, 0, blur);
        using var blurred = surface.Snapshot();

        FaceDetector.Detect(detector, blurred).ShouldNotBeEmpty();
        FaceWorker.Find(detector, recogniser, blurred).ShouldBeEmpty();
    }

    [Fact]
    public async Task place_the_crew_left_to_right_with_boxes_inside_the_photo()
    {
        var faces = (await FacesAsync("crew.jpg")).OrderBy(face => face.Left).ToList();

        faces.ShouldAllBe(face => face.Left >= 0 && face.Top >= 0 && face.Left + face.Width <= 1 && face.Top + face.Height <= 1 && face.Width > 0.05f);
        faces[0].Left.ShouldBeLessThan(0.3f);
        faces[2].Left.ShouldBeGreaterThan(0.6f);
    }

    [Fact]
    public async Task put_faces_of_the_same_person_closer_than_faces_of_others()
    {
        var armstrong = Vector((await FacesAsync("armstrong.jpg")).Single());
        var armstrongPosing = Vector((await FacesAsync("armstrong-pose.jpg")).Single());
        var aldrin = Vector((await FacesAsync("aldrin.jpg")).Single());
        var crew = (await FacesAsync("crew.jpg")).OrderBy(face => face.Left).Select(Vector).ToList();

        var same = Embedding.Similarity(armstrong, armstrongPosing);
        same.ShouldBeGreaterThan(Embedding.Similarity(armstrong, aldrin));
        same.ShouldBeGreaterThan(Embedding.Similarity(armstrongPosing, aldrin));
        Embedding.Similarity(crew[0], armstrongPosing).ShouldBeGreaterThan(Embedding.Similarity(crew[0], aldrin));
        Embedding.Similarity(crew[2], aldrin).ShouldBeGreaterThan(Embedding.Similarity(crew[2], armstrongPosing));
    }

    internal static async Task<List<PhotoFace>> FacesAsync(string photo)
    {
        var (detector, recogniser) = await SessionsAsync();
        using var image = PhotoRenderer.Upright(RealModels.Fixture(photo), null, FaceWorker.DecodeEdge).ShouldBeOfType<Option<SKImage>.Some>().Value;

        return FaceWorker.Find(detector, recogniser, image);
    }

    private static float[] Vector(PhotoFace face) => Embedding.FromBytes(face.Embedding);

    private static async Task<(InferenceSession Detector, InferenceSession Recogniser)> SessionsAsync()
        => (RealModels.Host.Session(await RealModels.PathAsync(AiModels.FaceDetector)), RealModels.Host.Session(await RealModels.PathAsync(AiModels.FaceRecogniser)));
}
