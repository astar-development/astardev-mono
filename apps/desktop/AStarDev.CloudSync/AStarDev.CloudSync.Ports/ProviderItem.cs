using AStarDev.CloudSync.Domain;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Ports;

/// <summary>One file or folder as the provider reports it. A report of remote state, never a decision about what to do with it.</summary>
/// <param name="RemoteItemId">The provider's stable identity for the item.</param>
/// <param name="Path">Where the item sits now. Changes when the item is renamed or moved.</param>
/// <param name="ItemType">File or folder.</param>
/// <param name="Size">Content size in bytes.</param>
/// <param name="ModifiedUtc">When the provider last recorded a change to the item, in UTC.</param>
/// <param name="ParentRemoteItemId">The provider's identity for the folder that holds the item now, so a deleted folder's contents can be found by id rather than by a path that may be stale. None when the provider did not say, as for the drive root.</param>
public sealed record ProviderItem(RemoteItemId RemoteItemId, RelativePath Path, ItemType ItemType, long Size, DateTimeOffset ModifiedUtc, Option<RemoteItemId> ParentRemoteItemId)
{
    /// <summary>The provider's content hash in the text it reports it, such as OneDrive's base64 <c>quickXorHash</c>. None for folders and when the provider gave none.</summary>
    public Option<string> ContentHash { get; init; } = Option.None<string>();

    /// <summary>An item whose containing folder the provider did not report; it is never linked to a parent, so deleting a folder never removes it.</summary>
    /// <param name="remoteItemId">The provider's stable identity for the item.</param>
    /// <param name="path">Where the item sits now.</param>
    /// <param name="itemType">File or folder.</param>
    /// <param name="size">Content size in bytes.</param>
    /// <param name="modifiedUtc">When the provider last recorded a change to the item, in UTC.</param>
    public ProviderItem(RemoteItemId remoteItemId, RelativePath path, ItemType itemType, long size, DateTimeOffset modifiedUtc)
        : this(remoteItemId, path, itemType, size, modifiedUtc, Option.None<RemoteItemId>())
    {
    }
}
