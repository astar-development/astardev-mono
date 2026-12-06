namespace AStarDev.CloudSync.IPC;

/// <summary>
/// Asks the daemon for one part of the classification export file. Part zero builds the file, which includes a scan of every file path; later parts, asked for under the same <paramref name="ExportId"/>, are cut from that same file. The daemon keeps one export at a time and drops it once its last
/// part is sent.
/// Fails with <see cref="HandlerFailed"/>, carrying a message fit for display, when the file cannot be built or the export is no longer held.
/// </summary>
/// <param name="ExportId">Chosen by the caller, new for every export.</param>
/// <param name="Part">The part wanted, from zero.</param>
/// <example>
/// <code>
/// var first = await client.QueryAsync(new ExportClassification(Guid.NewGuid(), 0), cancellationToken);
/// </code>
/// </example>
public sealed record ExportClassification(Guid ExportId, int Part) : IQuery<ClassificationExportPartView>;
