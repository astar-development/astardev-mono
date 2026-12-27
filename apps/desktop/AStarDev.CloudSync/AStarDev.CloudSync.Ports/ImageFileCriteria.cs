using AStarDev.CloudSync.Domain;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Ports;

/// <summary>What <see cref="IImageFileStore.ListAsync"/> reads.</summary>
/// <param name="After">Only entries whose item id sorts after this one, in the store's item id order; none starts at the first.</param>
/// <param name="SinceChange">Only files whose change number is above this cursor, and the items removed after it; none lists every file and no removed item.</param>
/// <param name="Extensions">The extensions of the files to list, in lower case and without the dot; those to leave out when <paramref name="AllExcept"/> is set.</param>
/// <param name="Take">The most entries to read, at least one.</param>
/// <param name="AllExcept">Whether to list every file except those with one of <paramref name="Extensions"/>.</param>
public sealed record ImageFileCriteria(Option<ItemId> After, Option<long> SinceChange, IReadOnlyList<string> Extensions, int Take, bool AllExcept = false);
