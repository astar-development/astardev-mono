namespace AStarDev.CloudSync.IPC;

/// <summary>One part of the classification export file, answering <see cref="ExportClassification"/>.</summary>
/// <param name="Content">The bytes of this part, at most <see cref="ClassificationTransferLimits.PartSize"/>. All parts joined in order are the UTF-8 JSON file.</param>
/// <param name="Parts">How many parts the file has in all. At least one.</param>
public sealed record ClassificationExportPartView(byte[] Content, int Parts);
