namespace AStarDev.PhotoAndFileManager.Albums;

/// <summary>A screen whose current view can be saved as an album, such as a search or the photos picked on the timeline.</summary>
internal interface IAlbumSource
{
    /// <summary>The name the new album starts with.</summary>
    string AlbumName { get; }

    /// <summary>The rules the view's filters become; empty when it has none.</summary>
    AlbumRules AlbumRules { get; }

    /// <summary>The photos added by hand, such as those picked; empty when none.</summary>
    IReadOnlyList<Guid> AlbumItems { get; }
}
