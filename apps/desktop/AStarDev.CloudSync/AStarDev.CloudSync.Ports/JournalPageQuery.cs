namespace AStarDev.CloudSync.Ports;

/// <summary>Which entries <see cref="IEventJournal.PageAsync"/> reads, and which page of them.</summary>
/// <param name="FromUtc">The start of the range, inclusive.</param>
/// <param name="ToUtc">The end of the range, inclusive.</param>
/// <param name="EventTypes">The kinds of occurrence to keep; empty keeps every kind.</param>
/// <param name="Skip">How many of the newest matching entries to pass over. Zero or more.</param>
/// <param name="Take">The most entries to return. At least one.</param>
public sealed record JournalPageQuery(DateTimeOffset FromUtc, DateTimeOffset ToUtc, IReadOnlyList<string> EventTypes, int Skip, int Take);
