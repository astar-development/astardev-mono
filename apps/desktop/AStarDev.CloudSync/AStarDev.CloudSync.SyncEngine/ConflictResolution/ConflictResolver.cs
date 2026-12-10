using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Errors;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.SyncEngine;

/// <summary>
/// Applies the user's decision for conflicts. A decision becomes durable operations through <see cref="SyncPlanner"/>, so executors still do the work and the baseline of an item still moves only when its operation succeeds.
/// Every decision is journaled, and every resolution is announced to the <see cref="IConflictEventSink"/>. Nothing is discarded unless the user chose the side that no longer has the file.
/// </summary>
public sealed class ConflictResolver
{
    private readonly ConflictStores stores;
    private readonly KeepBothCopyWriter copies;
    private readonly ResolutionRecorder recorder;
    private readonly SyncPlanner planner;
    private readonly ILogger<ConflictResolver> logger;

    internal ConflictResolver(ConflictStores stores, KeepBothCopyWriter copies, ResolutionRecorder recorder, SyncPlanner planner, ILogger<ConflictResolver> logger)
    {
        this.stores = stores;
        this.copies = copies;
        this.recorder = recorder;
        this.planner = planner;
        this.logger = logger;
    }

    /// <summary>
    /// Applies one choice to each conflict, in order; one that cannot be resolved does not stop the rest. Keep local, keep remote and keep both queue operations at <see cref="OperationPriority.UserInitiated"/>, mark the conflict
    /// <see cref="ConflictStatus.Resolved"/>, journal <c>ConflictResolved</c> and announce it. Keep both first copies the local file to <c>&lt;name&gt; (Conflict - yyyy-MM-dd HHmmss)&lt;ext&gt;</c>, with a numeric suffix on a clash,
    /// and records the copy as a new local item that the planner uploads. If the item's state has been forgotten and no operation is pending, the choice closes the stale conflict without queuing work, because neither side remains.
    /// Defer marks the conflict <see cref="ConflictStatus.Deferred"/> and changes nothing about the item, journals <c>ConflictDeferred</c> and announces nothing, because the conflict stays listed and can still be resolved.
    /// </summary>
    /// <param name="conflictIds">The conflicts to resolve. Empty resolves nothing.</param>
    /// <param name="choice">The one choice applied to every conflict.</param>
    /// <param name="cancellationToken">Cancelling stops before the next conflict and surfaces as <see cref="OperationCanceledException"/>; conflicts already resolved stay resolved.</param>
    /// <returns>One result per id, in the order given: success, or why that conflict was not resolved, for example <see cref="ConflictNotOpen"/> for one that was already resolved. An open or a deferred conflict can be resolved.</returns>
    public async Task<IReadOnlyList<Result<Unit, ResolutionError>>> ResolveAsync(IReadOnlyList<ConflictId> conflictIds, ConflictResolution choice, CancellationToken cancellationToken)
    {
        var outcomes = new List<Result<Unit, ResolutionError>>(conflictIds.Count);

        foreach (var id in conflictIds) outcomes.Add(await ResolveOneAsync(id, choice, cancellationToken));
        if (choice != ConflictResolution.Defer && conflictIds.Count > 0) await SyncMetrics.Shared.RefreshOpenConflictsAsync(stores.Conflicts, cancellationToken);

        return outcomes;
    }

    /// <summary>Reads the stored count of open and deferred conflicts into the <c>cloudsync.sync.conflicts.open</c> gauge, so it is correct after a restart. Resolving and detecting conflicts keeps it current afterwards.</summary>
    /// <param name="cancellationToken">Cancelling abandons the read and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>Success, or the <see cref="StoreError"/> that stopped the read, in which case the gauge keeps its last value.</returns>
    public Task<Result<Unit, StoreError>> RefreshOpenConflictCountAsync(CancellationToken cancellationToken) => SyncMetrics.Shared.RefreshOpenConflictsAsync(stores.Conflicts, cancellationToken);

    private static Fail<T, ResolutionError> Stored<T>(StoreError error) => new(new ResolutionStoreFailed(error));

    private static Task<Result<T, ResolutionError>> Read<T>(Task<Result<T, StoreError>> read) => read.MapErrorAsync(StoreFailed);

    private static ResolutionError StoreFailed(StoreError error) => new ResolutionStoreFailed(error);

    private static Fail<T, ResolutionError> Refusal<T>(ConflictItemGone reason) => new(reason);

    private static Fail<T, ResolutionError> Refusal<T>(ConflictItemBusy reason) => new(reason);

    private async Task<Result<Unit, ResolutionError>> ResolveOneAsync(ConflictId id, ConflictResolution choice, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return await stores.Conflicts.GetAsync(id, cancellationToken) switch
        {
            Ok<Conflict, StoreError> { Value.Status: ConflictStatus.Open or ConflictStatus.Deferred } open => await ApplyAsync(open.Value, choice, cancellationToken),
            Ok<Conflict, StoreError> => new Fail<Unit, ResolutionError>(new ConflictNotOpen(id)),
            Fail<Conflict, StoreError> fail => Stored<Unit>(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    private async Task<Result<Unit, ResolutionError>> ApplyAsync(Conflict conflict, ConflictResolution choice, CancellationToken cancellationToken)
    {
        using var span = WorkflowTelemetry.StartConflictResolution(conflict, choice);
        var outcome = await ApplyCoreAsync(conflict, choice, cancellationToken);

        return outcome.TapError(error => WorkflowTelemetry.Fail(span, error.Value?.GetType().Name ?? "unknown", "The conflict could not be resolved."));
    }

    private async Task<Result<Unit, ResolutionError>> ApplyCoreAsync(Conflict conflict, ConflictResolution choice, CancellationToken cancellationToken)
    {
        if (choice == ConflictResolution.Defer) return await DeferAsync(conflict, cancellationToken);

        return await LoadAsync(conflict, cancellationToken) switch
        {
            Ok<Loaded, ResolutionError> loaded => await ResolveLoadedAsync(conflict, choice, loaded.Value, cancellationToken),
            Fail<Loaded, ResolutionError> { Error.Value: ConflictItemGone } => await ResolveForgottenAsync(conflict, choice, cancellationToken),
            Fail<Loaded, ResolutionError> fail => new Fail<Unit, ResolutionError>(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    private Task<Result<Unit, ResolutionError>> ResolveForgottenAsync(Conflict conflict, ConflictResolution choice, CancellationToken cancellationToken)
        => Read(stores.Conflicts.UpdateStatusAsync(conflict.Id, ConflictStatus.Resolved, cancellationToken))
            .BindAsync(_ => FinishAsync(conflict, choice, Option.None<RelativePath>(), cancellationToken));

    private Task<Result<Unit, ResolutionError>> ResolveLoadedAsync(Conflict conflict, ConflictResolution choice, Loaded context, CancellationToken cancellationToken)
        => CopyIfNeededAsync(conflict, choice, context, cancellationToken)
            .BindAsync(copy => Read(planner.QueueAsync(conflict.SyncJobId, context.State, ResolutionPlanner.Plan(conflict.Type, context.State, choice), [], Option.Some(OperationPriority.UserInitiated), cancellationToken))
                .BindAsync(_ => Read(stores.Conflicts.UpdateStatusAsync(conflict.Id, ConflictStatus.Resolved, cancellationToken)))
                .BindAsync(_ => FinishAsync(conflict, choice, copy, cancellationToken)));

    private async Task<Result<Option<RelativePath>, ResolutionError>> CopyIfNeededAsync(Conflict conflict, ConflictResolution choice, Loaded context, CancellationToken cancellationToken)
        => choice == ConflictResolution.KeepBoth && ResolutionPlanner.NeedsCopy(context.State)
            ? (await copies.CopyAsync(conflict, context.Job, context.State.Local!, context.Items, cancellationToken)).Map(copied => Option.Some(copied))
            : new Ok<Option<RelativePath>, ResolutionError>(Option.None<RelativePath>());

    private async Task<Result<Unit, ResolutionError>> FinishAsync(Conflict conflict, ConflictResolution choice, Option<RelativePath> copy, CancellationToken cancellationToken)
    {
        SyncMetrics.Shared.ConflictResolved(choice.ToString());
        SyncLog.ConflictResolved(logger, conflict.Id.Value, conflict.ItemId.Value, conflict.SyncJobId.Value, choice.ToString());
        var recorded = await recorder.RecordAsync(conflict with { Status = ConflictStatus.Resolved }, choice, copy, cancellationToken);
        if (copy is Option<RelativePath>.Some) await ReplanAsync(conflict.SyncJobId, cancellationToken);

        return recorded;
    }

    private Task<Result<Unit, ResolutionError>> DeferAsync(Conflict conflict, CancellationToken cancellationToken)
        => Read(stores.Conflicts.UpdateStatusAsync(conflict.Id, ConflictStatus.Deferred, cancellationToken))
            .BindAsync(_ => recorder.RecordAsync(conflict with { Status = ConflictStatus.Deferred }, ConflictResolution.Defer, Option.None<RelativePath>(), cancellationToken));

    private Task<Result<Loaded, ResolutionError>> LoadAsync(Conflict conflict, CancellationToken cancellationToken)
        => Read(stores.Jobs.GetAsync(conflict.SyncJobId, cancellationToken))
            .BindAsync(job => Read(stores.Items.ListAsync(conflict.SyncJobId, cancellationToken))
                .BindAsync(items => Read(stores.Known.ListAsync(conflict.SyncJobId, cancellationToken))
                    .BindAsync(known => Read(stores.Operations.ListAsync(cancellationToken))
                        .BindAsync(operations => Task.FromResult(LoadedOf(conflict, job, items, known, operations))))));

    private static Result<Loaded, ResolutionError> LoadedOf(Conflict conflict, SyncJob job, IReadOnlyList<StoredItem> items, IReadOnlyList<KnownEntry> known, IReadOnlyList<Operation> operations)
    {
        if (IsBusy(conflict, operations)) return Refusal<Loaded>(new ConflictItemBusy(conflict.Id));

        return Option.FromNullable(CanonicalStateBuilder.Build(items, known).FirstOrDefault(candidate => candidate.ItemId == conflict.ItemId))
            .Match<Result<Loaded, ResolutionError>>(
                state => new Ok<Loaded, ResolutionError>(new Loaded(job, state, items)),
                () => Refusal<Loaded>(new ConflictItemGone(conflict.Id)));
    }

    private static bool IsBusy(Conflict conflict, IReadOnlyList<Operation> operations) => SyncPlanner.BusyItems(operations).Contains(conflict.ItemId);

    private async Task ReplanAsync(SyncJobId jobId, CancellationToken cancellationToken)
    {
        if (await planner.PlanAsync(jobId, cancellationToken) is Fail<PlanSummary, StoreError> failure) EngineLog.PlanningAfterKeepBothFailed(logger, jobId.Value, failure.Error.Value, ErrorInfo.CodeOf(failure.Error.Value));
    }

    private sealed record Loaded(SyncJob Job, CanonicalItemState State, IReadOnlyList<StoredItem> Items);
}
