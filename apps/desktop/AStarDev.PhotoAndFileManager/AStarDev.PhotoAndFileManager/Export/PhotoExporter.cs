using System.IO.Compression;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Photos;
using SkiaSharp;

namespace AStarDev.PhotoAndFileManager.Export;

/// <summary>
/// Copies photos to a folder or a zip: as originals or resized JPEGs, with location and camera data stripped if asked, renamed by date or keeping
/// their names, in their folders or flattened. Names that clash get " (2)", " (3)" and so on; existing files are never overwritten.
/// </summary>
/// <param name="localisation">The texts for why a photo was skipped.</param>
internal sealed class PhotoExporter(LocalisationService localisation)
{
    /// <summary>Exports <paramref name="photos"/>; a photo that cannot be exported is skipped with why, and the rest carry on.</summary>
    /// <param name="photos">The photos to export.</param>
    /// <param name="options">How.</param>
    /// <param name="progress">Told after each photo.</param>
    /// <param name="cancellationToken">Stops the export; a zip being written is removed.</param>
    /// <returns>What was written and skipped; or why the destination could not be written.</returns>
    public async Task<Result<ExportResult, string>> ExportAsync(IReadOnlyList<Photo> photos, ExportOptions options, IProgress<ExportProgress>? progress, CancellationToken cancellationToken)
    {
        var zipPath = options.ZipName is { } zipName ? Unique(options.Destination, Path.GetFileNameWithoutExtension(zipName), ".zip") : null;
        try
        {
            Directory.CreateDirectory(options.Destination);
            await using var zipFile = zipPath is null ? null : new FileStream(zipPath, FileMode.CreateNew);
            await using var zip = zipFile is null ? null : new ZipArchive(zipFile, ZipArchiveMode.Create);
            var result = await WriteAllAsync(photos, options, zip, progress, cancellationToken);

            return result;
        }
        catch (OperationCanceledException)
        {
            if (zipPath is not null) File.Delete(zipPath);
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return exception.Message;
        }
    }

    private async Task<ExportResult> WriteAllAsync(IReadOnlyList<Photo> photos, ExportOptions options, ZipArchive? zip, IProgress<ExportProgress>? progress, CancellationToken cancellationToken)
    {
        var (written, skipped, used, bytes) = (new List<string>(), new List<ExportSkip>(), new HashSet<string>(StringComparer.OrdinalIgnoreCase), 0L);
        foreach (var photo in photos)
        {
            cancellationToken.ThrowIfCancellationRequested();
            switch (await ContentAsync(photo, options, cancellationToken))
            {
                case Ok<(byte[] Bytes, string Extension), string> content:
                    var name = Name(photo, options, content.Value.Extension, used, zip is null ? options.Destination : null);
                    try
                    {
                        await WriteAsync(zip, options.Destination, name, content.Value.Bytes, cancellationToken);
                        written.Add(name);
                        bytes += content.Value.Bytes.Length;
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                    {
                        skipped.Add(new ExportSkip(photo.RelativePath, exception.Message));
                    }

                    break;
                case Fail<(byte[], string), string> failed:
                    skipped.Add(new ExportSkip(photo.RelativePath, failed.Error));
                    break;
            }

            progress?.Report(new ExportProgress(written.Count + skipped.Count, photos.Count));
        }

        return new ExportResult(written, skipped, bytes);
    }

    // shortcut: holds one file in memory at a time, fine for photos; stream videos straight across if exports of long videos run short of memory.
    private async Task<Result<(byte[] Bytes, string Extension), string>> ContentAsync(Photo photo, ExportOptions options, CancellationToken cancellationToken)
    {
        if (photo.LocalPath is not { } path || !File.Exists(path)) return localisation.Get(PhotoManagerText.ExportNotLocal);

        var extension = Path.GetExtension(path).ToLowerInvariant();
        if (photo.IsVideo)
        {
            return options.StripMetadata ? localisation.Get(PhotoManagerText.ExportVideoNotStripped) : (await File.ReadAllBytesAsync(path, cancellationToken), extension);
        }

        var original = await File.ReadAllBytesAsync(path, cancellationToken);
        if (options.LongEdge is null && !options.StripMetadata) return (original, extension);
        if (options.LongEdge is null && JpegMetadata.IsJpeg(original)) return (JpegMetadata.Strip(original, photo.Orientation), extension);

        // Resized, or a non-JPEG original stripped: the pixels are turned upright and re-encoded, which writes no metadata.
        if (PhotoRenderer.Upright(path, photo.Orientation, options.LongEdge ?? int.MaxValue) is not Option<SKImage>.Some upright) return localisation.Get(PhotoManagerText.ExportUnreadable);

        using var image = upright.Value;
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, Math.Clamp(options.Quality, 1, 100));
        var exif = options.StripMetadata || !JpegMetadata.IsJpeg(original) ? null : JpegMetadata.UprightExif(original);

        return (JpegMetadata.Rewrite(data.AsSpan(), exif), ".jpg");
    }

    private static string Name(Photo photo, ExportOptions options, string extension, HashSet<string> used, string? folder)
    {
        var stem = options.RenameByDate && (photo.TimelineDate ?? photo.DateTaken) is { } taken
            ? taken.ToString("yyyy-MM-dd HH.mm.ss", System.Globalization.CultureInfo.InvariantCulture)
            : Path.GetFileNameWithoutExtension(photo.RelativePath);
        var directory = options.KeepFolders ? Path.GetDirectoryName(photo.RelativePath.Replace('\\', '/'))?.Replace('\\', '/') ?? string.Empty : string.Empty;
        var prefix = directory.Length == 0 ? string.Empty : directory + "/";
        for (var copy = 1; ; copy++)
        {
            var name = $"{prefix}{stem}{(copy == 1 ? string.Empty : $" ({copy})")}{extension}";
            if ((folder is null || !File.Exists(Path.Combine(folder, name))) && used.Add(name)) return name;
        }
    }

    private static async Task WriteAsync(ZipArchive? zip, string destination, string name, byte[] bytes, CancellationToken cancellationToken)
    {
        if (zip is not null)
        {
            // Photos are already compressed; storing them saves time for no loss of size.
            await using var entry = await zip.CreateEntry(name, CompressionLevel.NoCompression).OpenAsync(cancellationToken);
            await entry.WriteAsync(bytes, cancellationToken);
            return;
        }

        var path = Path.Combine(destination, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var file = new FileStream(path, FileMode.CreateNew);
        await file.WriteAsync(bytes, cancellationToken);
    }

    private static string Unique(string folder, string stem, string extension)
    {
        for (var copy = 1; ; copy++)
        {
            var path = Path.Combine(folder, $"{stem}{(copy == 1 ? string.Empty : $" ({copy})")}{extension}");
            if (!File.Exists(path)) return path;
        }
    }
}
