namespace AStarDev.CloudSync.Presentation.SyncScopes;

/// <summary>A tick or untick of one remote folder.</summary>
/// <param name="FolderId">The provider's id of the folder.</param>
/// <param name="Selected"><see langword="true"/> when the folder was ticked.</param>
public sealed record ScopeChange(string FolderId, bool Selected)
{
    /// <summary>The drive-relative folder path, used to update an existing parent selection.</summary>
    public string Path { get; init; } = string.Empty;
}
