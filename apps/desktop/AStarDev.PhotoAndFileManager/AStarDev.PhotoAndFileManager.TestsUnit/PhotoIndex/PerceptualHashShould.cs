using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.Photos;

namespace AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;

public sealed class PerceptualHashShould : IDisposable
{
    private static readonly int[] Scenes = [1, 2, 3, 4, 5, 6];

    private readonly string folder = Directory.CreateTempSubdirectory("perceptual-hash-").FullName;

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void keep_a_resized_copy_saved_at_lower_quality_within_the_similarity_threshold(int scene)
    {
        using var bitmap = SyntheticPhotos.Scene(scene, 1600, 1200);
        var original = SyntheticPhotos.Jpeg(bitmap, 92);
        var copy = SyntheticPhotos.ResizedJpeg(original, 640, 480, 55);

        var (dHash, pHash) = Distances(Hash(Save("original.jpg", original)), Hash(Save("copy.jpg", copy)));

        TestContext.Current.TestOutputHelper?.WriteLine($"scene {scene}: resized copy dHash {dHash}, pHash {pHash}");
        dHash.ShouldBeLessThanOrEqualTo(PerceptualHash.DefaultSimilarityThreshold);
        pHash.ShouldBeLessThanOrEqualTo(PerceptualHash.DefaultSimilarityThreshold);
    }

    [Fact]
    public void keep_unrelated_photos_beyond_the_similarity_threshold()
    {
        var hashes = Scenes.Select(scene =>
        {
            using var bitmap = SyntheticPhotos.Scene(scene, 1600, 1200);

            return Hash(Save($"scene-{scene}.jpg", SyntheticPhotos.Jpeg(bitmap, 92)));
        }).ToList();

        var pairs = (from first in Enumerable.Range(0, hashes.Count) from second in Enumerable.Range(first + 1, hashes.Count - first - 1) select Distances(hashes[first], hashes[second])).ToList();

        TestContext.Current.TestOutputHelper?.WriteLine($"unrelated: dHash {string.Join(",", pairs.Select(pair => pair.DHash))}; pHash {string.Join(",", pairs.Select(pair => pair.PHash))}");
        pairs.ShouldAllBe(pair => pair.DHash > PerceptualHash.DefaultSimilarityThreshold && pair.PHash > PerceptualHash.DefaultSimilarityThreshold);
    }

    [Fact]
    public void stand_the_photo_upright_by_its_orientation_before_hashing()
    {
        using var upright = SyntheticPhotos.Scene(7, 800, 600);
        using var sideways = SyntheticPhotos.StoredSideways(upright);
        var uprightPath = Save("upright.jpg", SyntheticPhotos.Jpeg(upright, 92));
        var sidewaysPath = Save("sideways.jpg", SyntheticPhotos.Jpeg(sideways, 92));

        var turned = Distances(Hash(uprightPath, 1), Hash(sidewaysPath, 6));
        var unturned = Distances(Hash(uprightPath, 1), Hash(sidewaysPath, null));

        turned.DHash.ShouldBeLessThanOrEqualTo(PerceptualHash.DefaultSimilarityThreshold);
        turned.PHash.ShouldBeLessThanOrEqualTo(PerceptualHash.DefaultSimilarityThreshold);
        unturned.DHash.ShouldBeGreaterThan(PerceptualHash.DefaultSimilarityThreshold);
    }

    [Theory]
    [InlineData("vector.svg", "SVG files are not hashed.")]
    [InlineData("icon.ico", "ICO files are not hashed.")]
    [InlineData("animated.gif", "Animated GIF files are not hashed.")]
    [InlineData("header.heic", "Similarity is unavailable for this file: it cannot be decoded here and has no embedded preview.")]
    public void skip_files_it_never_hashes_with_a_reason(string fixture, string reason)
        => Problem(PhotoMetadataReaderShould.Fixture(fixture)).ShouldBe(new PhotoNotProcessed(ProcessingState.Skipped, reason));

    [Fact]
    public void hash_a_still_gif() => Hash(PhotoMetadataReaderShould.Fixture("still.gif"));

    [Fact]
    public void hash_the_embedded_jpeg_preview_of_a_raw_file()
    {
        using var bitmap = SyntheticPhotos.Scene(8, 320, 240);
        var preview = SyntheticPhotos.Jpeg(bitmap, 90);

        var raw = Hash(Save("camera.dng", ThumbnailCacheShould.TiffWithThumbnail(preview)));

        // The preview is decoded whole rather than scaled in the decoder, so a bit or two may differ from hashing the JPEG itself.
        var (dHash, pHash) = Distances(raw, Hash(Save("preview.jpg", preview)));
        dHash.ShouldBeLessThanOrEqualTo(2);
        pHash.ShouldBeLessThanOrEqualTo(2);
    }

    [Fact]
    public void fail_with_a_reason_for_a_missing_or_broken_file()
    {
        var broken = Save("broken.jpg", "not an image"u8.ToArray());

        Problem(Path.Combine(folder, "gone.jpg")).ShouldBe(new PhotoNotProcessed(ProcessingState.Failed, "The file is not on disk."));
        Problem(broken).ShouldBe(new PhotoNotProcessed(ProcessingState.Failed, "The file could not be decoded."));
    }

    [Theory]
    [InlineData(0L, 0L, 0)]
    [InlineData(0b1011L, 0b0001L, 2)]
    [InlineData(0L, -1L, 64)]
    [InlineData(long.MinValue, 0L, 1)]
    public void count_the_bits_two_hashes_differ_in(long first, long second, int distance) => PerceptualHash.Distance(first, second).ShouldBe(distance);

    public void Dispose() => Directory.Delete(folder, true);

    internal static PerceptualHashes Hash(string path, int? orientation = null)
        => PerceptualHash.Compute(path, orientation).ShouldBeOfType<Ok<PerceptualHashes, PhotoNotProcessed>>().Value;

    private static PhotoNotProcessed Problem(string path) => PerceptualHash.Compute(path, null).ShouldBeOfType<Fail<PerceptualHashes, PhotoNotProcessed>>().Error;

    private static (int DHash, int PHash) Distances(PerceptualHashes first, PerceptualHashes second)
        => (PerceptualHash.Distance(first.DHash, second.DHash), PerceptualHash.Distance(first.PHash, second.PHash));

    private string Save(string name, byte[] bytes) => SyntheticPhotos.Save(Path.Combine(folder, name), bytes);
}
