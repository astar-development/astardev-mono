using System.Text.Json;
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
    private const string ResolvedEvent = "ConflictResolved";
    private const string DeferredEvent = "ConflictDeferred";

    private readonly IConflictStore conflictStore;
    private readonly ISyncJobStore jobStore;
    private readonly IItemStateStore itemStore;
    private readonly IKnownSnapshotStore knownStore;
    private readonly IOperationStore operationStore;
    private readonly ILocalObservationStore observations;
    private readonly ILocalFileStore files;
    private readonly IEventJournal journal;
    private readonly IConflictEventSink conflictEvents;
    private readonly SyncPlanner planner;
    private readonly TimeProvider timeProvider;
    private readonly ILogger<ConflictResolver> logger;

    internal ConflictResolver(IConflictStore conflictStore, ISyncJobStore jobStore, IItemStateStore itemStore, IKnownSnapshotStore knownStore, IOperationStore operationStore, ILocalObservationStore observations, ILocalFileStore files, IEventJournal journal, IConflictEventSink conflictEvents, SyncPlanner planner, TimeProvider timeProvider, ILogger<ConflictResolver> logger)
    {
        this.conflictStore = conflictStore;
        this.jobStore = jobStore;
        this.itemStore = itemStore;
        this.knownStore = knownStore;
        this.operationStore = operationStore;
        this.observations = observations;
        this.files = files;
        this.journal = journal;
        this.conflictEvents = conflictEvents;
        this.planner = planner;
        this.timeProvider = timeProvider;
        this.logger = logger;
    }

    /// <summary>
    /// Applies one choice to each conflict, in order; one that cannot be resolved does not stop the rest. Keep local, keep remote and keep both queue operations at <see cref="OperationPriority.UserInitiated"/>, mark the conflict
    /// <see cref="ConflictStatus.Resolved"/>, journal <c>ConflictResolved</c> and announce it. Keep both first copies the local file to <c>&lt;name&gt; (Conflict - yyyy-MM-dd HHmmss)&lt;ext&gt;</c>, with a numeric suffix on a clash,
    /// and records the copy as a new local item that the planner uploads. Defer marks the conflict <see cref="ConflictStatus.Deferred"/> and changes nothing about the item, journals <c>ConflictDeferred</c> and announces nothing, because the conflict stays listed and can still be resolved.
    /// </summary>
    /// <param name="conflictIds">The conflicts to resolve. Empty resolves nothing.</param>
    /// <param name="choice">The one choice applied to every conflict.</param>
    /// <param name="cancellationToken">Cancelling stops before the next conflict and surfaces as <see cref="OperationCanceledException"/>; conflicts already resolved stay resolved.</param>
    /// <returns>One result per id, in the order given: success, or why that conflict was not resolved, for example <see cref="ConflictNotOpen"/> for one that was already resolved. An open or a deferred conflict can be resolved.</returns>
    public async Task<IReadOnlyList<Result<Unit, ResolutionError>>> ResolveAsync(IReadOnlyList<ConflictId> conflictIds, ConflictResolution choice, CancellationToken cancellationToken)
    {
        var outcomes = new List<Result<Unit, ResolutionError>>(conflictIds.Count);

        foreach (var id in conflictIds) outcomes.Add(await ResolveOneAsync(id, choice, cancellationToken));
        if (choice != ConflictResolution.Defer && conflictIds.Count > 0) await SyncMetrics.Shared.RefreshOpenConflictsAsync(conflictStore, cancellationToken);

        return outcomes;
    }

    /// <summary>Reads the stored count of open and deferred conflicts into the <c>cloudsync.sync.conflicts.open</c> gauge, so it is correct after a restart. Resolving and detecting conflicts keeps it current afterwards.</summary>
    /// <param name="cancellationToken">Cancelling abandons the read and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>Success, or the <see cref="StoreError"/> that stopped the read, in which case the gauge keeps its last value.</returns>
    public Task<Result<Unit, StoreError>> RefreshOpenConflictCountAsync(CancellationToken cancellationToken) => SyncMetrics.Shared.RefreshOpenConflictsAsync(conflictStore, cancellationToken);

    private static Fail<T, ResolutionError> Stored<T>(StoreError error) => new(new ResolutionStoreFailed(error));

    private static Task<Result<T, ResolutionError>> Read<T>(Task<Result<T, StoreError>> read) => read.MapErrorAsync(StoreFailed);

    private static ResolutionError StoreFailed(StoreError error) => new ResolutionStoreFailed(error);

    private static Fail<T, ResolutionError> Refusal<T>(ConflictItemGone reason) => new(reason);

    private static Fail<T, ResolutionError> Refusal<T>(ConflictItemBusy reason) => new(reason);

    private static Fail<T, ResolutionError> Refusal<T>(KeepBothCopyFailed reason) => new(reason);

    private async Task<Result<Unit, ResolutionError>> ResolveOneAsync(ConflictId id, ConflictResolution choice, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return await conflictStore.GetAsync(id, cancellationToken) switch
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
        => choice == ConflictResolution.Defer
            ? await DeferAsync(conflict, cancellationToken)
            : await LoadAsync(conflict, cancellationToken).BindAsync(context => ResolveLoadedAsync(conflict, choice, context, cancellationToken));

    private Task<Result<Unit, ResolutionError>> ResolveLoadedAsync(Conflict conflict, ConflictResolution choice, Loaded context, CancellationToken cancellationToken)
        => CopyIfNeededAsync(conflict, choice, context, cancellationToken)
            .BindAsync(copy => Read(planner.QueueAsync(conflict.SyncJobId, context.State, ResolutionPlanner.Plan(conflict.Type, context.State, choice), [], Option.Some(OperationPriority.UserInitiated), cancellationToken))
                .BindAsync(_ => Read(conflictStore.UpdateStatusAsync(conflict.Id, ConflictStatus.Resolved, cancellationToken)))
                .BindAsync(_ => FinishAsync(conflict, choice, copy, cancellationToken)));

    private async Task<Result<Option<RelativePath>, ResolutionError>> CopyIfNeededAsync(Conflict conflict, ConflictResolution choice, Loaded context, CancellationToken cancellationToken)
        => choice == ConflictResolution.KeepBoth && ResolutionPlanner.NeedsCopy(context.State)
            ? (await CopyLocalAsync(conflict, context, cancellationToken)).Map(copied => Option.Some(copied))
            : new Ok<Option<RelativePath>, ResolutionError>(Option.None<RelativePath>());

    private async Task<Result<Unit, ResolutionError>> FinishAsync(Conflict conflict, ConflictResolution choice, Option<RelativePath> copy, CancellationToken cancellationToken)
    {
        SyncMetrics.Shared.ConflictResolved(choice.ToString());
        SyncLog.ConflictResolved(logger, conflict.Id.Value, conflict.ItemId.Value, conflict.SyncJobId.Value, choice.ToString());
        var recorded = await RecordAsync(conflict with { Status = ConflictStatus.Resolved }, choice, copy, cancellationToken);
        if (copy is Option<RelativePath>.Some) await ReplanAsync(conflict.SyncJobId, cancellationToken);

        return recorded;
    }

    private Task<Result<Unit, ResolutionError>> DeferAsync(Conflict conflict, CancellationToken cancellationToken)
        => Read(conflictStore.UpdateStatusAsync(conflict.Id, ConflictStatus.Deferred, cancellationToken))
            .BindAsync(_ => RecordAsync(conflict with { Status = ConflictStatus.Deferred }, ConflictResolution.Defer, Option.None<RelativePath>(), cancellationToken));

    private Task<Result<Loaded, ResolutionError>> LoadAsync(Conflict conflict, CancellationToken cancellationToken)
        => Read(jobStore.GetAsync(conflict.SyncJobId, cancellationToken))
            .BindAsync(job => Read(itemStore.ListAsync(conflict.SyncJobId, cancellationToken))
                .BindAsync(items => Read(knownStore.ListAsync(conflict.SyncJobId, cancellationToken))
                    .BindAsync(known => Read(operationStore.ListAsync(cancellationToken))
                        .BindAsync(operations => Task.FromResult(LoadedOf(conflict, job, items, known, operations))))));

    private static Result<Loaded, ResolutionError> LoadedOf(Conflict conflict, SyncJob job, IReadOnlyList<StoredItem> items, IReadOnlyList<KnownEntry> known, IReadOnlyList<Operation> operations)
        => Option.FromNullable(CanonicalStateBuilder.Build(items, known).FirstOrDefault(candidate => candidate.ItemId == conflict.ItemId)).Match(
            Result<Loaded, ResolutionError> (state) => IsBusy(conflict, operations) ? Refusal<Loaded>(new ConflictItemBusy(conflict.Id)) : new Ok<Loaded, ResolutionError>(new Loaded(job, state, items)),
            () => Refusal<Loaded>(new ConflictItemGone(conflict.Id)));

    private static bool IsBusy(Conflict conflict, IReadOnlyList<Operation> operations) => SyncPlanner.BusyItems(operations).Contains(conflict.ItemId);

    private async Task<Result<RelativePath, ResolutionError>> CopyLocalAsync(Conflict conflict, Loaded context, CancellationToken cancellationToken)
    {
        var local = context.State.Local!;
        var root = context.Job.LocalRootPath;
        var taken = context.Items.Select(item => item.Path).ToHashSet();
        var target = KeepBoth.NameCopy(local.Path, timeProvider.GetUtcNow(), path => taken.Contains(path) || files.Exists(root, path));

        return files.OpenRead(root, local.Path) switch
        {
            Ok<Stream, ProviderError> content => await WriteCopyAsync(conflict, context, local, target, content.Value, cancellationToken),
            Fail<Stream, ProviderError> fail => Refusal<RelativePath>(new KeepBothCopyFailed(conflict.Id, Describe(fail.Error))),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    private async Task<Result<RelativePath, ResolutionError>> WriteCopyAsync(Conflict conflict, Loaded context, LocalSnapshot local, RelativePath target, Stream content, CancellationToken cancellationToken)
    {
        Result<LocalSnapshot, ProviderError> written;
        await using (content.ConfigureAwait(false)) written = await files.WriteAsync(context.Job.LocalRootPath, target, content, local.ModifiedUtc, cancellationToken);
        if (written is Fail<LocalSnapshot, ProviderError> writeFailure) return Refusal<RelativePath>(new KeepBothCopyFailed(conflict.Id, Describe(writeFailure.Error)));

        var snapshot = new LocalSnapshot(target, local.Size, local.ModifiedUtc, null, local.Fingerprint);
        var recorded = await observations.RecordAsync(conflict.SyncJobId, [snapshot], [], timeProvider.GetUtcNow(), cancellationToken);

        return recorded is Fail<Unit, StoreError> recordFailure ? Stored<RelativePath>(recordFailure.Error) : new Ok<RelativePath, ResolutionError>(target);
    }

    private static string Describe(ProviderError error) => error.Value?.ToString() ?? "unknown";

    private async Task<Result<Unit, ResolutionError>> RecordAsync(Conflict conflict, ConflictResolution choice, Option<RelativePath> copy, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var payload = JsonSerializer.Serialize(new { conflictId = conflict.Id.Value, syncJobId = conflict.SyncJobId.Value, itemId = conflict.ItemId.Value, type = conflict.Type.ToString(), resolution = choice.ToString(), copyPath = copy is Option<RelativePath>.Some path ? path.Value.Value : null });
        var entry = new JournalEntry(Guid.NewGuid(), now, choice == ConflictResolution.Defer ? DeferredEvent : ResolvedEvent, conflict.Id.Value, payload);
        if (await journal.AppendAsync(entry, cancellationToken) is Fail<Unit, StoreError> failure) return Stored<Unit>(failure.Error);

        if (choice != ConflictResolution.Defer) await conflictEvents.ResolvedAsync(conflict, choice.ToString(), now, cancellationToken);

        return new Ok<Unit, ResolutionError>(Unit.Instance);
    }

    private async Task ReplanAsync(SyncJobId jobId, CancellationToken cancellationToken)
    {
        if (await planner.PlanAsync(jobId, cancellationToken) is Fail<PlanSummary, StoreError> failure) EngineLog.PlanningAfterKeepBothFailed(logger, jobId.Value, failure.Error.Value, ErrorInfo.CodeOf(failure.Error.Value));
    }

    private sealed record Loaded(SyncJob Job, CanonicalItemState State, IReadOnlyList<StoredItem> Items);
}
