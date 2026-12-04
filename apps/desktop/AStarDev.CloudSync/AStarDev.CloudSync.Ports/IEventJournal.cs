using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Ports;

/// <summary>
/// The append-only record, pruned by age, of significant occurrences, such as conflicts detected and resolved. Failure is a <see cref="StoreError"/> value, never an exception;
/// cancellation is not a failure and propagates as <see cref="OperationCanceledException"/>.
/// </summary>
public interface IEventJournal
{
    /// <summary>Adds an entry. Entries are never changed, and are removed only by <see cref="PruneAsync"/>.</summary>
    /// <param name="entry">The entry to keep.</param>
    /// <param name="cancellationToken">Cancelling before the write completes stores nothing.</param>
    /// <returns>Success once stored, or <see cref="StorageFailed"/>.</returns>
    Task<Result<Unit, StoreError>> AppendAsync(JournalEntry entry, CancellationToken cancellationToken);

    /// <summary>Lists what happened to one aggregate.</summary>
    /// <param name="aggregateId">The aggregate whose entries to read.</param>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>The entries oldest first; empty for an unknown aggregate; or <see cref="StorageFailed"/>.</returns>
    Task<Result<IReadOnlyList<JournalEntry>, StoreError>> ListAsync(Guid aggregateId, CancellationToken cancellationToken);

    /// <summary>Lists every entry that occurred in a time range, whatever it is about.</summary>
    /// <param name="fromUtc">The start of the range, inclusive.</param>
    /// <param name="toUtc">The end of the range, inclusive.</param>
    /// <param name="eventTypes">The kinds of occurrence to keep; empty keeps every kind.</param>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>The entries oldest first; empty when none match; or <see cref="StorageFailed"/>.</returns>
    Task<Result<IReadOnlyList<JournalEntry>, StoreError>> ListAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, IReadOnlyList<string> eventTypes, CancellationToken cancellationToken);

    /// <summary>Tells when one of the entries <see cref="ListAsync(DateTimeOffset, DateTimeOffset, IReadOnlyList{string}, CancellationToken)"/> would list last occurred, without reading the entries.</summary>
    /// <param name="fromUtc">The start of the range, inclusive.</param>
    /// <param name="toUtc">The end of the range, inclusive.</param>
    /// <param name="eventTypes">The kinds of occurrence to look at; empty looks at every kind.</param>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>The latest time; none when nothing matches; or <see cref="StorageFailed"/>.</returns>
    Task<Result<Option<DateTimeOffset>, StoreError>> LatestAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, IReadOnlyList<string> eventTypes, CancellationToken cancellationToken);

    /// <summary>Reads one page of the entries <see cref="ListAsync(DateTimeOffset, DateTimeOffset, IReadOnlyList{string}, CancellationToken)"/> would list, newest first, so a long trail can be shown a page at a time.</summary>
    /// <param name="fromUtc">The start of the range, inclusive.</param>
    /// <param name="toUtc">The end of the range, inclusive.</param>
    /// <param name="eventTypes">The kinds of occurrence to keep; empty keeps every kind.</param>
    /// <param name="skip">How many of the newest matching entries to pass over. Zero or more.</param>
    /// <param name="take">The most entries to return. At least one.</param>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>The page, newest first, with the number of matching entries; or <see cref="StorageFailed"/>.</returns>
    Task<Result<Page<JournalEntry>, StoreError>> PageAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, IReadOnlyList<string> eventTypes, int skip, int take, CancellationToken cancellationToken);

    /// <summary>Removes the entries that occurred before a moment, which is how the audit retention is enforced. Safe to call twice: the second call removes nothing.</summary>
    /// <param name="olderThanUtc">Entries that occurred strictly before this moment are removed.</param>
    /// <param name="cancellationToken">Cancelling before the delete completes removes nothing.</param>
    /// <returns>How many entries were removed, or <see cref="StorageFailed"/>.</returns>
    Task<Result<int, StoreError>> PruneAsync(DateTimeOffset olderThanUtc, CancellationToken cancellationToken);
}
