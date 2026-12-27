using System.Diagnostics;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Ai;
using AStarDev.PhotoAndFileManager.Photos;
using SkiaSharp;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Integration;

/// <summary>The real CLIP ViT-B/32 model on public-domain NASA photos.</summary>
public sealed class ClipModelShould
{
    private static readonly (string Photo, string Caption)[] Captioned =
    [
        ("earth.jpg", "a photo of the planet earth seen from space"),
        ("launch.jpg", "a photo of a rocket launching"),
        ("armstrong-pose.jpg", "a portrait photo of an astronaut")
    ];

    private static readonly string[] Distractors = ["a photo of a bowl of fruit", "a photo of a dog on a beach", "a photo of a city street at night"];

    [Fact]
    public async Task tokenize_as_clip_does()
    {
        var tokenizer = ClipTokenizer.Load(await RealModels.PathAsync(AiModels.ClipVocabulary), await RealModels.PathAsync(AiModels.ClipMerges));

        tokenizer.Encode("A photo of a cat.").ShouldBe([49406, 320, 1125, 539, 320, 2368, 269, 49407]);
    }

    [Fact]
    public async Task find_each_photo_closest_to_its_own_caption()
    {
        var encoder = await TextEncoderAsync();
        var captions = Captioned.Select(pair => pair.Caption).Concat(Distractors).ToList();
        var texts = captions.Select(encoder.Embed).ToList();
        var session = RealModels.Host.Session(await RealModels.PathAsync(AiModels.ClipImage));

        foreach (var (photo, caption) in Captioned)
        {
            var image = Embed(session, RealModels.Fixture(photo));
            var scores = texts.Select(text => Embedding.Similarity(image, text)).ToList();

            captions[scores.IndexOf(scores.Max())].ShouldBe(caption, $"scores: {string.Join(", ", scores.Select(score => score.ToString("F3")))}");
        }
    }

    [Fact]
    public async Task embed_photos_fast_enough_for_a_whole_library_in_a_night()
    {
        var session = RealModels.Host.Session(await RealModels.PathAsync(AiModels.ClipImage));
        var photos = Captioned.Select(pair => RealModels.Fixture(pair.Photo)).ToList();
        _ = Embed(session, photos[0]);

        const int Count = 30;
        var timer = Stopwatch.StartNew();
        for (var index = 0; index < Count; index++) _ = Embed(session, photos[index % photos.Count]);
        timer.Stop();

        var perSecond = Count / timer.Elapsed.TotalSeconds;
        TestContext.Current.SendDiagnosticMessage($"CLIP image embeddings: {perSecond:F1} photos a second on {RealModels.Host.Threads} threads");
        perSecond.ShouldBeGreaterThan(1);
    }

    private static async Task<ClipTextEncoder> TextEncoderAsync()
        => (await ClipTextEncoder.LoadAsync(RealModels.Store, RealModels.Host, CancellationToken.None)).ShouldBeOfType<Ok<ClipTextEncoder, string>>().Value;

    private static float[] Embed(Microsoft.ML.OnnxRuntime.InferenceSession session, string path)
    {
        using var image = PhotoRenderer.Upright(path, null, ClipImageEncoder.DecodeEdge(500, 625)).ShouldBeOfType<Option<SKImage>.Some>().Value;

        return ClipImageEncoder.Embed(session, image);
    }
}
