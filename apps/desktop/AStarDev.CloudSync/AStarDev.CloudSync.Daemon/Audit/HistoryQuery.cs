using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Answers <see cref="GetHistory"/> from the <see cref="IOperationStore"/>, the job and account stores and the item state.</summary>
internal sealed class HistoryQuery(IOperationStore operations, OperationLookup lookup)
{
    private const string Completed = "Completed";
    private const string Failed = "Failed";
    private static readonly OperationStatus[] finished = [OperationStatus.Completed, OperationStatus.Failed, OperationStatus.DeadLetter];

    /// <summary>Lists the most recently finished operations that completed or failed, at most <see cref="ApplicationConstants.HistoryListLimit"/>, latest finish first, narrowed by every filter the query sets, so one answer always fits an IPC frame however long the history is.</summary>
    /// <returns>
    /// The matching operations, empty when none match. Each is timed, ordered and date-filtered by when it finished, or by when it was queued if no finish time was recorded. An operation that gave up after its retries counts as failed. An operation whose item or account the daemon no longer knows
    /// keeps an empty path or provider and fails the path or provider filter when that filter is set.
    /// <see cref="HandlerFailed"/> carries a store failure worded for the user. Cancellation propagates as <see cref="OperationCanceledException"/>.
    /// </returns>
    public Task<Result<HistoryView, IpcError>> HandleAsync(GetHistory query, CancellationToken cancellationToken) => ListAsync(query, ApplicationConstants.HistoryListLimit, cancellationToken);

    /// <summary>Lists every operation <see cref="HandleAsync"/> would, without its limit, for an export that is written to a file and never sent as one IPC frame.</summary>
    /// <returns>The same results and failures as <see cref="HandleAsync"/>.</returns>
    public Task<Result<HistoryView, IpcError>> ListAllAsync(GetHistory query, CancellationToken cancellationToken) => ListAsync(query, int.MaxValue, cancellationToken);

    private async Task<Result<HistoryView, IpcError>> ListAsync(GetHistory query, int limit, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return await operations.ListLatestFinishedAsync(StatusesOf(query), PathOf(query).Match(path => path, () => string.Empty), IsNarrowedAfterRead(query) ? int.MaxValue : limit, cancellationToken)
            .BindAsync(newest => DescribeAsync(query, limit, [.. newest.Where(operation => Keeps(query, operation))], cancellationToken))
            .MapErrorAsync(Failure);
    }

    private async Task<Result<HistoryView, StoreError>> DescribeAsync(GetHistory query, int limit, IReadOnlyList<Operation> finished, CancellationToken cancellationToken)
        => finished.Count == 0
            ? new Ok<HistoryView, StoreError>(new HistoryView([]))
            : await lookup.ProvidersAsync(cancellationToken)
                .BindAsync(async Task<Result<HistoryView, StoreError>> (providerOf) => (await lookup.ItemsAsync(finished, cancellationToken))
                    .Map(stateOf => new HistoryView([.. finished.Select(operation => EntryOf(operation, providerOf.GetValueOrDefault(operation.SyncJobId, string.Empty), stateOf.GetValueOrDefault(operation.ItemId))).Where(entry => Matches(query, entry)).Take(limit)])));

    private static OperationStatus[] StatusesOf(GetHistory query)
        => Option.FromNullable(query.Status).Match(
            status => [.. finished.Where(finished => string.Equals(status, OutcomeOf(finished), StringComparison.OrdinalIgnoreCase))],
            () => finished);

    private static bool IsNarrowedAfterRead(GetHistory query)
        => query.Type is not null || query.From is not null || query.To is not null || query.Provider is not null;

    private static bool Keeps(GetHistory query, Operation operation)
        => Passes(Option.FromNullable(query.Type), type => string.Equals(type, operation.Type.ToString(), StringComparison.OrdinalIgnoreCase))
            && Passes(Option.FromNullable(query.From), from => TimeOf(operation) >= from)
            && Passes(Option.FromNullable(query.To), to => TimeOf(operation) <= to);

    private static bool Matches(GetHistory query, HistoryEntryView entry)
        => Passes(Option.FromNullable(query.Provider), provider => string.Equals(provider, entry.Provider, StringComparison.OrdinalIgnoreCase))
            // The store already narrowed by path; this drops an entry whose item is described by another row of the answer.
            && Passes(PathOf(query), path => entry.Path.Contains(path, StringComparison.OrdinalIgnoreCase));

    private static bool Passes<T>(Option<T> filter, Func<T, bool> test) => filter.Match(test, () => true);

    private static Option<string> PathOf(GetHistory query) => Option.FromNullable(query.Path).Bind(NonBlank);

    private static Option<string> NonBlank(string text) => string.IsNullOrWhiteSpace(text) ? Option.None<string>() : Option.Some(text);

    private static string OutcomeOf(OperationStatus status) => status == OperationStatus.Completed ? Completed : Failed;

    private static DateTimeOffset TimeOf(Operation operation) => operation.FinishedUtc ?? operation.CreatedUtc;

    private static HistoryEntryView EntryOf(Operation operation, string provider, CanonicalItemState? state)
        => new(operation.Id.Value, provider, operation.Type.ToString(), OutcomeOf(operation.Status), TimeOf(operation), OperationLookup.PathOf(state), OperationLookup.SizeOf(state));

    private static IpcError Failure(StoreError error) => new HandlerFailed(StoreErrorMessages.Describe(error, "read", "operation history"));
}
