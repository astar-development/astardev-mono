using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Classification;

/// <summary>Moves the classification vocabulary in and out as one UTF-8 JSON file, to back it up or take it to another install.</summary>
public interface IClassificationTransfer
{
    /// <summary>Writes every category, every term with its file count, and every unreviewed suggestion with its file count and first-name hint. The suggestions scan reads every file path.</summary>
    /// <param name="cancellationToken">Cancels the export.</param>
    /// <returns>The file, or <see cref="StorageFailed"/>.</returns>
    Task<Result<byte[], ClassificationError>> ExportAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Adds the categories and terms of an exported file that are missing, matched on category name ignoring case and on normalised term text. On a clash the file's source and status win.
    /// Nothing is deleted, file counts and suggestions are not read, and nothing is reclassified. Safe to call twice.
    /// </summary>
    /// <param name="file">The bytes of the file.</param>
    /// <param name="cancellationToken">Cancels the import; what was already written stays, and importing again completes it.</param>
    /// <returns>What changed, <see cref="InvalidImportFile"/> when the file is not a valid export, in which case nothing was written, or <see cref="StorageFailed"/>, which can leave part of the file imported.</returns>
    Task<Result<ClassificationImportSummary, ClassificationError>> ImportAsync(ReadOnlyMemory<byte> file, CancellationToken cancellationToken);
}
