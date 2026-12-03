namespace AStarDev.CloudSync.IPC;

/// <summary>
/// Asks the daemon what the import sent under <paramref name="ImportId"/> changed, once its last <see cref="ImportClassification"/> part was accepted. The daemon keeps the latest import only.
/// Fails with <see cref="HandlerFailed"/>, carrying a message fit for display, when it no longer holds that import.
/// </summary>
/// <param name="ImportId">The id the parts were sent under.</param>
/// <example>
/// <code>
/// var summary = await client.QueryAsync(new GetClassificationImportSummary(importId), cancellationToken);
/// </code>
/// </example>
public sealed record GetClassificationImportSummary(Guid ImportId) : IQuery<ClassificationImportSummaryView>;
