using AStarDev.CloudSync.Domain;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Ports;

/// <summary>One entry of an <see cref="ImageFileListing"/>: a file, or an item that is gone.</summary>
/// <param name="ItemId">Our identity for the item.</param>
/// <param name="File">The file; none when the item was removed, or is now stored neither on disk nor at the provider.</param>
public sealed record ImageFileEntry(ItemId ItemId, Option<ListedImageFile> File);
