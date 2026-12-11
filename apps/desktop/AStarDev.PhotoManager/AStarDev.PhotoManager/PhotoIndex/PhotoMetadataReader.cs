using System.Globalization;
using AStarDev.FunctionalParadigm;
using MetadataExtractor;
using MetadataExtractor.Formats.Bmp;
using MetadataExtractor.Formats.Exif;
using MetadataExtractor.Formats.Exif.Makernotes;
using MetadataExtractor.Formats.Gif;
using MetadataExtractor.Formats.Heif;
using MetadataExtractor.Formats.Jpeg;
using MetadataExtractor.Formats.Png;
using MetadataExtractor.Formats.WebP;

namespace AStarDev.PhotoManager.PhotoIndex;

/// <summary>What a photo says about itself: when, where and with what it was taken. Every field is <see langword="null"/> when the file does not record it.</summary>
/// <param name="DateTaken">
/// When it was taken, as local wall-clock time: the camera's clock as recorded in EXIF <c>DateTimeOriginal</c>;
/// when the photo records no date, the file's modified time converted to this machine's time zone.
/// </param>
/// <param name="DateTakenOffsetMinutes">
/// The UTC offset of <paramref name="DateTaken"/> in minutes: from EXIF <c>OffsetTimeOriginal</c>, or the machine zone's offset at the modified time.
/// <see langword="null"/> when the photo records a date but no offset, so the instant is unknown.
/// </param>
/// <param name="DateTakenEstimated">Whether <paramref name="DateTaken"/> is the file's modified time rather than read from the photo.</param>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
/// <param name="Orientation">The EXIF orientation, 1 to 8.</param>
/// <param name="CameraMake">The camera maker.</param>
/// <param name="CameraModel">The camera model.</param>
/// <param name="Latitude">The GPS latitude in degrees.</param>
/// <param name="Longitude">The GPS longitude in degrees.</param>
/// <param name="SubSecondTime">The sub-second part of the time taken, as recorded.</param>
/// <param name="BurstId">The camera's burst identifier, such as Apple's burst UUID.</param>
internal sealed record PhotoMetadata(
    DateTime DateTaken,
    int? DateTakenOffsetMinutes,
    bool DateTakenEstimated,
    int? Width,
    int? Height,
    int? Orientation,
    string? CameraMake,
    string? CameraModel,
    double? Latitude,
    double? Longitude,
    string? SubSecondTime,
    string? BurstId);

/// <summary>Why a photo's metadata was not read.</summary>
/// <param name="State"><see cref="ProcessingState.Skipped"/> for a kind of file that is never read; <see cref="ProcessingState.Failed"/> when reading went wrong.</param>
/// <param name="Reason">Why, in a few words.</param>
internal sealed record MetadataNotRead(ProcessingState State, string Reason);

/// <summary>Reads a photo's metadata with MetadataExtractor. SVG, ICO and animated GIF files are skipped; HEIC and RAW files are read like any other.</summary>
internal static class PhotoMetadataReader
{
    private static readonly Dictionary<string, string> SkippedExtensions = new(StringComparer.OrdinalIgnoreCase) { [".svg"] = "SVG", [".svgz"] = "SVG", [".ico"] = "ICO" };

    // The file format's own header first: EXIF sizes can be stale after an edit, and the first IFD of a RAW file is often its thumbnail.
    private static readonly (Type Directory, int Width, int Height)[] SizeTags =
    [
        (typeof(JpegDirectory), JpegDirectory.TagImageWidth, JpegDirectory.TagImageHeight),
        (typeof(PngDirectory), PngDirectory.TagImageWidth, PngDirectory.TagImageHeight),
        (typeof(HeicImagePropertiesDirectory), HeicImagePropertiesDirectory.TagImageWidth, HeicImagePropertiesDirectory.TagImageHeight),
        (typeof(GifHeaderDirectory), GifHeaderDirectory.TagImageWidth, GifHeaderDirectory.TagImageHeight),
        (typeof(WebPDirectory), WebPDirectory.TagImageWidth, WebPDirectory.TagImageHeight),
        (typeof(BmpHeaderDirectory), BmpHeaderDirectory.TagImageWidth, BmpHeaderDirectory.TagImageHeight),
        (typeof(ExifSubIfdDirectory), ExifDirectoryBase.TagExifImageWidth, ExifDirectoryBase.TagExifImageHeight),
        (typeof(ExifIfd0Directory), ExifDirectoryBase.TagImageWidth, ExifDirectoryBase.TagImageHeight)
    ];

    /// <summary>Reads the photo at <paramref name="path"/>.</summary>
    /// <param name="path">The absolute path of the file.</param>
    /// <param name="modifiedUtc">The file's modified time, used as an estimated date taken when the photo records none.</param>
    /// <param name="localZone">The machine's time zone; the estimate is the modified time in this zone, with the offset in force at that instant.</param>
    /// <returns>The metadata; or why it was skipped or could not be read.</returns>
    public static Result<PhotoMetadata, MetadataNotRead> Read(string path, DateTimeOffset modifiedUtc, TimeZoneInfo localZone)
    {
        if (SkippedExtensions.TryGetValue(Path.GetExtension(path), out var kind)) return Skipped(kind);
        if (!File.Exists(path)) return new MetadataNotRead(ProcessingState.Failed, "The file is not on disk.");

        return Try.Run(() => ImageMetadataReader.ReadMetadata(path)).Match(
            directories => directories.OfType<GifImageDirectory>().Skip(1).Any() ? Skipped("Animated GIF") : Describe(directories, TimeZoneInfo.ConvertTime(modifiedUtc, localZone)),
            exception => new MetadataNotRead(ProcessingState.Failed, exception.Message));
    }

    private static Result<PhotoMetadata, MetadataNotRead> Skipped(string kind) => new MetadataNotRead(ProcessingState.Skipped, $"{kind} files are skipped.");

    private static Result<PhotoMetadata, MetadataNotRead> Describe(IReadOnlyList<MetadataExtractor.Directory> directories, DateTimeOffset modifiedLocal)
    {
        var exif = directories.OfType<ExifSubIfdDirectory>().ToList();
        var taken = exif.Select(directory => directory.TryGetDateTime(ExifDirectoryBase.TagDateTimeOriginal, out var date) ? date : (DateTime?)null).FirstOrDefault(date => date is not null);
        var (width, height) = Size(directories);
        GeoLocation? location = directories.OfType<GpsDirectory>().Select(gps => gps.TryGetGeoLocation(out var found) && !found.IsZero ? (GeoLocation?)found : null).FirstOrDefault(found => found is not null);

        return new PhotoMetadata(
            taken ?? modifiedLocal.DateTime,
            taken is null ? (int)modifiedLocal.Offset.TotalMinutes : Offset(Text<ExifSubIfdDirectory>(directories, ExifDirectoryBase.TagTimeZoneOriginal)),
            taken is null,
            width,
            height,
            directories.OfType<ExifIfd0Directory>().Select(ifd0 => ifd0.TryGetInt32(ExifDirectoryBase.TagOrientation, out var orientation) ? orientation : (int?)null).FirstOrDefault(value => value is not null),
            Text<ExifIfd0Directory>(directories, ExifDirectoryBase.TagMake),
            Text<ExifIfd0Directory>(directories, ExifDirectoryBase.TagModel),
            location?.Latitude,
            location?.Longitude,
            Text<ExifSubIfdDirectory>(directories, ExifDirectoryBase.TagSubsecondTimeOriginal),
            Text<AppleMakernoteDirectory>(directories, AppleMakernoteDirectory.TagBurstUuid));
    }

    private static (int? Width, int? Height) Size(IReadOnlyList<MetadataExtractor.Directory> directories)
    {
        foreach (var (type, widthTag, heightTag) in SizeTags)
        {
            // A HEIC file lists its tiles and thumbnails too; the largest is the photo itself.
            var sizes = directories.Where(type.IsInstanceOfType)
                .Select(directory => directory.TryGetInt32(widthTag, out var width) && directory.TryGetInt32(heightTag, out var height) ? (width, height) : ((int, int)?)null)
                .OfType<(int Width, int Height)>()
                .ToList();
            if (sizes.Count > 0) return sizes.MaxBy(size => (long)size.Width * size.Height);
        }

        return (null, null);
    }

    private static string? Text<T>(IReadOnlyList<MetadataExtractor.Directory> directories, int tag)
        where T : MetadataExtractor.Directory
        => directories.OfType<T>().Select(directory => directory.GetString(tag)?.Trim('\0', ' ')).FirstOrDefault(text => !string.IsNullOrEmpty(text));

    // OffsetTimeOriginal is "+01:00" or "-05:30".
    private static int? Offset(string? text)
        => text is ['+' or '-', .. var rest] && TimeSpan.TryParseExact(rest, @"hh\:mm", CultureInfo.InvariantCulture, out var offset)
            ? (int)offset.TotalMinutes * (text[0] == '-' ? -1 : 1)
            : null;
}
