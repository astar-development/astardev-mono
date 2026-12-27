using System.IO.Compression;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Export;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using SkiaSharp;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Export;

public sealed class PhotoExporterShould : IDisposable
{
    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);

    private readonly string folder = Path.Combine(Path.GetTempPath(), $"export-{Guid.NewGuid():N}");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Out => Path.Combine(folder, "out");

    [Fact]
    public async Task strip_location_and_camera_data_from_an_original_and_keep_its_orientation()
    {
        var result = await ExportAsync([Fixture("holiday/full-exif.jpg")], new ExportOptions(Out));

        var metadata = Metadata(Path.Combine(Out, "full-exif.jpg"));
        result.Written.ShouldBe(["full-exif.jpg"]);
        (metadata.Latitude, metadata.CameraMake, metadata.Orientation, metadata.Width).ShouldBe((null, null, 6, 16));
    }

    [Fact]
    public async Task copy_an_original_untouched_when_not_stripping()
    {
        var photo = Fixture("holiday/full-exif.jpg");

        _ = await ExportAsync([photo], new ExportOptions(Out, StripMetadata: false));

        (await File.ReadAllBytesAsync(Path.Combine(Out, "full-exif.jpg"), Token)).ShouldBe(await File.ReadAllBytesAsync(photo.LocalPath!, Token));
    }

    [Fact]
    public async Task resize_to_the_long_edge_turned_upright_without_metadata()
    {
        var photo = Fixture("big.png", width: 400, height: 200, orientation: 6);

        var result = await ExportAsync([photo], new ExportOptions(Out, LongEdge: 100, Quality: 80));

        using var bitmap = SKBitmap.Decode(Path.Combine(Out, "big.jpg"));
        result.Written.ShouldBe(["big.jpg"]);
        (bitmap.Width, bitmap.Height).ShouldBe((50, 100));
        Metadata(Path.Combine(Out, "big.jpg")).Orientation.ShouldBeNull();
    }

    [Fact]
    public async Task keep_camera_data_when_resizing_without_stripping_and_reset_the_orientation()
    {
        _ = await ExportAsync([Fixture("holiday/full-exif.jpg")], new ExportOptions(Out, LongEdge: 2048, StripMetadata: false));

        var metadata = Metadata(Path.Combine(Out, "full-exif.jpg"));
        (metadata.CameraMake, metadata.Orientation, metadata.Width, metadata.Height).ShouldBe(("Apple", 1, 8, 16));
        metadata.Latitude.ShouldNotBeNull();
    }

    [Fact]
    public async Task write_a_zip_keeping_folders_and_numbering_names_that_clash()
    {
        var photos = new[] { Fixture("holiday/full-exif.jpg"), Fixture("home/full-exif.jpg"), Fixture("holiday/full-exif.jpg") };

        var kept = await ExportAsync(photos, new ExportOptions(Out, ZipName: "Holiday", KeepFolders: true));
        var flat = await ExportAsync(photos, new ExportOptions(Out, ZipName: "Holiday"));

        kept.Written.ShouldBe(["holiday/full-exif.jpg", "home/full-exif.jpg", "holiday/full-exif (2).jpg"]);
        flat.Written.ShouldBe(["full-exif.jpg", "full-exif (2).jpg", "full-exif (3).jpg"]);
        await using var zip = await ZipFile.OpenReadAsync(Path.Combine(Out, "Holiday.zip"), Token);
        zip.Entries.Select(entry => entry.FullName).ShouldBe(kept.Written);
        File.Exists(Path.Combine(Out, "Holiday (2).zip")).ShouldBeTrue();
    }

    [Fact]
    public async Task rename_by_date_and_never_overwrite_a_file_already_there()
    {
        var photo = Fixture("holiday/full-exif.jpg");
        photo.DateTaken = new DateTime(2024, 7, 14, 10, 30, 5);
        Directory.CreateDirectory(Out);
        await File.WriteAllTextAsync(Path.Combine(Out, "2024-07-14 10.30.05.jpg"), "mine", Token);

        var result = await ExportAsync([photo], new ExportOptions(Out, RenameByDate: true));

        result.Written.ShouldBe(["2024-07-14 10.30.05 (2).jpg"]);
        (await File.ReadAllTextAsync(Path.Combine(Out, "2024-07-14 10.30.05.jpg"), Token)).ShouldBe("mine");
    }

    [Fact]
    public async Task skip_missing_files_and_videos_it_cannot_strip_and_report_progress()
    {
        var missing = new Photo { ItemId = Guid.NewGuid(), RelativePath = "gone.jpg" };
        var video = Fixture("clip.mp4");
        video.IsVideo = true;
        var reports = new List<ExportProgress>();

        var result = await ExportAsync([missing, video, Fixture("holiday/full-exif.jpg")], new ExportOptions(Out), new Progress(reports));

        result.Skipped.ShouldBe([
            new ExportSkip("gone.jpg", "The file is not on this computer."),
            new ExportSkip("clip.mp4", "Location cannot be removed from videos, so it was left out.")
        ]);
        result.Written.ShouldBe(["full-exif.jpg"]);
        reports.ShouldBe([new ExportProgress(1, 3), new ExportProgress(2, 3), new ExportProgress(3, 3)]);
    }

    [Fact]
    public async Task remove_a_half_written_zip_when_cancelled()
    {
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();

        _ = await Should.ThrowAsync<OperationCanceledException>(() => new PhotoExporter(English).ExportAsync([Fixture("holiday/full-exif.jpg")], new ExportOptions(Out, ZipName: "Holiday"), null, cancel.Token));

        File.Exists(Path.Combine(Out, "Holiday.zip")).ShouldBeFalse();
    }

    public void Dispose()
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
    }

    private static PhotoMetadata Metadata(string path)
        => PhotoMetadataReader.Read(path, DateTime.UtcNow, TimeZoneInfo.Utc).ShouldBeOfType<Ok<PhotoMetadata, PhotoNotProcessed>>().Value;

    private async Task<ExportResult> ExportAsync(IReadOnlyList<Photo> photos, ExportOptions options, IProgress<ExportProgress>? progress = null)
        => (await new PhotoExporter(English).ExportAsync(photos, options, progress, Token)).ShouldBeOfType<Ok<ExportResult, string>>().Value;

    // A copy of a fixture, or a plain image of the given size, under the source folder at relativePath.
    private Photo Fixture(string relativePath, int width = 0, int height = 0, int? orientation = null)
    {
        var path = Path.Combine(folder, "source", relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (relativePath.EndsWith("full-exif.jpg", StringComparison.Ordinal))
        {
            File.Copy(PhotoMetadataReaderShould.Fixture("full-exif.jpg"), path, true);
            orientation = 6;
        }
        else if (width > 0)
        {
            using var bitmap = new SKBitmap(width, height);
            bitmap.Erase(SKColors.Teal);
            using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(path, data.ToArray());
        }
        else
        {
            File.WriteAllBytes(path, [0, 0, 0, 24]);
        }

        return new Photo { ItemId = Guid.NewGuid(), RelativePath = relativePath, LocalPath = path, Orientation = orientation };
    }

    // Reports straight away, unlike Progress<T>, which posts to the thread pool.
    private sealed class Progress(List<ExportProgress> reports) : IProgress<ExportProgress>
    {
        public void Report(ExportProgress value) => reports.Add(value);
    }
}
