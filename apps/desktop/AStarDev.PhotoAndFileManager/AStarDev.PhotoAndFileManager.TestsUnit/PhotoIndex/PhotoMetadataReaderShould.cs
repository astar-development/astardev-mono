using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.PhotoIndex;

namespace AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;

public sealed class PhotoMetadataReaderShould : IDisposable
{
    private static readonly DateTimeOffset Modified = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly TimeZoneInfo London = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");

    private readonly string folder = Directory.CreateTempSubdirectory("photo-metadata-").FullName;

    public static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "PhotoIndex", "Fixtures", name);

    [Fact]
    public void read_the_date_taken_with_its_offset_from_a_jpeg()
    {
        var metadata = Read("full-exif.jpg");

        (metadata.DateTaken, metadata.DateTakenOffsetMinutes, metadata.DateTakenEstimated).ShouldBe((new DateTime(2024, 7, 14, 18, 30, 5), 60, false));
    }

    [Fact]
    public void read_the_size_orientation_and_camera_from_a_jpeg()
    {
        var metadata = Read("full-exif.jpg");

        (metadata.Width, metadata.Height, metadata.Orientation, metadata.CameraMake, metadata.CameraModel).ShouldBe((16, 8, 6, "Apple", "iPhone 15 Pro"));
    }

    [Fact]
    public void read_the_gps_position_from_a_jpeg()
    {
        var metadata = Read("full-exif.jpg");

        metadata.Latitude.ShouldNotBeNull().ShouldBe(51.5007, 0.0001);
        metadata.Longitude.ShouldNotBeNull().ShouldBe(-0.1246, 0.0001);
    }

    [Fact]
    public void read_the_sub_second_time_and_the_apple_burst_id_from_a_jpeg()
    {
        var metadata = Read("full-exif.jpg");

        (metadata.SubSecondTime, metadata.BurstId).ShouldBe(("042", "5A4E2D8C-1F3B-4C6D-9E7A-0B1C2D3E4F50"));
    }

    [Fact]
    public void fall_back_to_the_modified_time_flagged_as_an_estimate_when_the_photo_records_no_date()
    {
        var metadata = Read("no-exif.png");

        (metadata.DateTaken, metadata.DateTakenOffsetMinutes, metadata.DateTakenEstimated).ShouldBe((new DateTime(2026, 6, 1, 13, 0, 0), 60, true));
        (metadata.Width, metadata.Height).ShouldBe((12, 10));
        (metadata.Orientation, metadata.CameraMake, metadata.CameraModel, metadata.Latitude, metadata.Longitude, metadata.SubSecondTime, metadata.BurstId)
            .ShouldBe((null, null, null, null, null, null, null));
    }

    [Theory]
    [InlineData("2026-03-29T00:59:59Z", "2026-03-29T00:59:59", 0)]
    [InlineData("2026-03-29T01:00:00Z", "2026-03-29T02:00:00", 60)]
    [InlineData("2026-10-25T00:59:59Z", "2026-10-25T01:59:59", 60)]
    [InlineData("2026-10-25T01:00:00Z", "2026-10-25T01:00:00", 0)]
    public void estimate_the_date_in_local_wall_clock_time_with_the_offset_in_force_at_that_instant(string modifiedUtc, string expected, int offsetMinutes)
    {
        var modified = DateTimeOffset.Parse(modifiedUtc, System.Globalization.CultureInfo.InvariantCulture);

        var metadata = PhotoMetadataReader.Read(Fixture("no-exif.png"), modified, London).ShouldBeOfType<Ok<PhotoMetadata, PhotoNotProcessed>>().Value;

        (metadata.DateTaken, metadata.DateTakenOffsetMinutes, metadata.DateTakenEstimated)
            .ShouldBe((DateTime.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), offsetMinutes, true));
    }

    [Fact]
    public void read_the_size_camera_and_date_from_a_heic()
    {
        var metadata = Read("header.heic");

        (metadata.Width, metadata.Height, metadata.CameraMake, metadata.CameraModel).ShouldBe((64, 48, "Apple", "iPhone 12"));
        (metadata.DateTaken, metadata.DateTakenOffsetMinutes, metadata.DateTakenEstimated).ShouldBe((new DateTime(2023, 1, 2, 3, 4, 5), null, false));
    }

    [Fact]
    public void read_a_gif_with_a_single_frame()
        => (Read("still.gif").Width, Read("still.gif").Height).ShouldBe((8, 8));

    [Theory]
    [InlineData("vector.svg", "SVG")]
    [InlineData("icon.ico", "ICO")]
    [InlineData("animated.gif", "Animated GIF")]
    public void skip_svg_ico_and_animated_gif_with_a_reason(string name, string reason)
        => NotRead(Fixture(name)).ShouldBe(new PhotoNotProcessed(ProcessingState.Skipped, $"{reason} files are skipped."));

    [Fact]
    public void fail_with_a_reason_for_a_file_that_is_not_on_disk()
        => NotRead(Path.Combine(folder, "gone.jpg")).ShouldBe(new PhotoNotProcessed(ProcessingState.Failed, "The file is not on disk."));

    [Fact]
    public void fail_with_a_reason_for_a_file_that_cannot_be_read()
    {
        var corrupt = Path.Combine(folder, "corrupt.jpg");
        File.WriteAllText(corrupt, "not an image");

        var problem = NotRead(corrupt);

        problem.State.ShouldBe(ProcessingState.Failed);
        problem.Reason.ShouldNotBeNullOrWhiteSpace();
    }

    public void Dispose() => Directory.Delete(folder, true);

    private static PhotoMetadata Read(string name) => PhotoMetadataReader.Read(Fixture(name), Modified, London).ShouldBeOfType<Ok<PhotoMetadata, PhotoNotProcessed>>().Value;

    private static PhotoNotProcessed NotRead(string path) => PhotoMetadataReader.Read(path, Modified, London).ShouldBeOfType<Fail<PhotoMetadata, PhotoNotProcessed>>().Error;
}
