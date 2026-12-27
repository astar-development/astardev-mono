namespace AStarDev.CloudSync.IPC;

/// <summary>One term the user or another program linked to a file.</summary>
/// <param name="ItemId">The file, as in <see cref="ImageFileView.ItemId"/>.</param>
/// <param name="TermId">The term, as in <see cref="ClassificationTermView.Id"/>.</param>
public sealed record UserFileTagView(Guid ItemId, Guid TermId);
