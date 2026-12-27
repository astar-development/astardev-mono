using AStarDev.CloudSync.Domain;

namespace AStarDev.CloudSync.Ports;

/// <summary>A link between an item and a term that the user or another program made.</summary>
/// <param name="ItemId">The item.</param>
/// <param name="TermId">The term.</param>
public sealed record UserFileLink(ItemId ItemId, TermId TermId);
