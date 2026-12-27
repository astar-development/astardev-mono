namespace AStarDev.PhotoAndFileManager.Export;

/// <summary>How photos are exported.</summary>
/// <param name="Destination">The folder written to; a zip is written inside it.</param>
/// <param name="ZipName">Writes one zip of this name in <paramref name="Destination"/>; none writes loose files.</param>
/// <param name="LongEdge">Resizes to JPEG with this longest side, never enlarging; none copies the originals.</param>
/// <param name="Quality">JPEG quality, 1 to 100, when resizing or re-encoding.</param>
/// <param name="StripMetadata">Removes location (GPS) and camera data, keeping only the orientation.</param>
/// <param name="RenameByDate">Names files by when they were taken, as <c>yyyy-MM-dd HH.mm.ss</c>.</param>
/// <param name="KeepFolders">Keeps the folders under the account root; otherwise every file goes in one folder.</param>
internal sealed record ExportOptions(
    string Destination,
    string? ZipName = null,
    int? LongEdge = null,
    int Quality = 90,
    bool StripMetadata = true,
    bool RenameByDate = false,
    bool KeepFolders = false);

/// <summary>How far an export has got.</summary>
/// <param name="Done">Photos dealt with, written or skipped.</param>
/// <param name="Total">Photos to deal with.</param>
internal sealed record ExportProgress(int Done, int Total);

/// <summary>A photo that was not exported.</summary>
/// <param name="Path">Its path under the account root.</param>
/// <param name="Reason">Why, ready to show.</param>
internal sealed record ExportSkip(string Path, string Reason);

/// <summary>What an export wrote.</summary>
/// <param name="Written">The paths written, under the destination or inside the zip.</param>
/// <param name="Skipped">The photos not exported, with why.</param>
/// <param name="Bytes">How many bytes were written, before zipping.</param>
internal sealed record ExportResult(IReadOnlyList<string> Written, IReadOnlyList<ExportSkip> Skipped, long Bytes);
