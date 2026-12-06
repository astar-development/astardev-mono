using System.Text.Json;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Observability;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.SyncEngine;

/// <summary>
/// Reconciles every item of a job and turns the decisions into durable work: operations on the queue and conflicts for the user.
/// It decides and plans only; executors do the work, and the baseline of an item moves only when its last operation succeeds.
/// </summary>
public sealed class SyncPlanner
{
    private const string ConflictDetectedEvent = "ConflictDetected";

    private static readonly OperationStatus[] busyStatuses = [OperationStatus.Pending, OperationStatus.Running, OperationStatus.DeadLetter];

    private static readonly Dictionary<ConflictReason, ConflictType> conflictTypes = new()
    {
        [ConflictReason.CreateCreate] = ConflictType.CreateCreate,
        [ConflictReason.ModifyModify] = ConflictType.ModifyModify,
        [ConflictReason.RenameRename] = ConflictType.RenameRename,
        [ConflictReason.KeepDelete] = ConflictType.KeepDelete
    };

    private readonly PlanInputStores inputs;
    private readonly PlanOutputs outputs;
    private readonly IReconciler reconciler = new Reconciler();
    private readonly TimeProvider timeProvider;
    private readonly ILogger<SyncPlanner> logger;
    private readonly SyncPlannerOptions options;

    internal SyncPlanner(PlanInputStores inputs, PlanOutputs outputs, TimeProvider timeProvider, ILogger<SyncPlanner> logger, SyncPlannerOptions options)
    {
        this.inputs = inputs;
        this.outputs = outputs;
        this.timeProvider = timeProvider;
        this.logger = logger;
        this.options = options;
    }

    /// <summary>
    /// Plans the work for every item of the job. An item gone from both sides loses its baseline and leftover rows, unless it still has such an operation, so the baselines do not pile up and a later item at the same path is new. An item that already has a pending, running or dead-lettered
    /// operation is left alone, so planning again never queues the same work twice;
    /// an item in conflict gets one open conflict per reason however often it is planned, and none while it has such work, which is how a resolved conflict is not raised again before its operations finish. A newly stored conflict is journaled as <c>ConflictDetected</c> and then announced to the
    /// <see cref="IConflictEventSink"/>.
    /// Items are planned a page of up to 500 at a time: each page reads only its items, the rows and baselines that share their paths and the job's rename candidates, which are read, indexed and built once per plan, so a plan never holds the whole job.
    /// Each page is written through <see cref="IPlanStore"/> in one transaction, so a store error leaves the failing page unwritten and earlier pages queued; the open conflict gauge is refreshed once per plan.
    /// </summary>
    /// <param name="jobId">The job to plan. Only items inside one of its scopes are planned: an item outside every scope is never uploaded and never deleted locally, so nothing happens without an explicit scope, and removing a scope leaves its local files alone. Its stored bootstrap mode governs
    /// only the first plan, while the job has no baseline and no operation: Download copies remote content over local, Upload copies local over remote, and neither deletes the other side's extra items. Merge, and every later plan, use the normal rules, so differing content on both sides is a
    /// conflict.</param>
    /// <param name="cancellationToken">Cancelling stops planning and surfaces as <see cref="OperationCanceledException"/>; batches already written stay queued and the batch being planned is not written.</param>
    /// <returns>How many operations were queued and conflicts stored, or the <see cref="StoreError"/> that stopped planning, including <see cref="SyncJobNotFound"/> when the job does not exist.</returns>
    public async Task<Result<PlanSummary, StoreError>> PlanAsync(SyncJobId jobId, CancellationToken cancellationToken)
    {
        var reconcileStarted = timeProvider.GetTimestamp();
        using var span = WorkflowTelemetry.StartPlan(jobId);
        using var scope = CorrelationScope.Begin(logger, syncJobId: jobId.Value.ToString());
        var outcome = await inputs.Jobs.GetAsync(jobId, cancellationToken).BindAsync(job =>
            inputs.Scopes.ListAsync(jobId, cancellationToken).BindAsync(scopes =>
                inputs.Items.ListIdsAsync(jobId, cancellationToken).BindAsync(rowIds =>
                    inputs.Known.ListIdsAsync(jobId, cancellationToken).BindAsync(knownIds =>
                        inputs.Operations.HasAnyAsync(jobId, cancellationToken).BindAsync(hasOperations =>
                            inputs.Operations.ListItemIdsAsync(jobId, busyStatuses, cancellationToken).BindAsync(busy =>
                                ItemNeighbourhood.ReadCandidatesAsync(inputs.Items, inputs.Known, jobId, cancellationToken)
                                    .BindAsync(candidates => PlanAllAsync(
                                        new PlanContext(jobId, BootstrapModeFor(job, knownIds, hasOperations), ItemNeighbourhood.Index(candidates), scopes, [.. busy]),
                                        [.. rowIds.Union(knownIds)],
                                        cancellationToken))))))));
        PerformanceMetrics.Shared.RecordReconciliation(timeProvider.GetElapsedTime(reconcileStarted));

        return outcome
            .TapError(failed => WorkflowTelemetry.Fail(span, failed.Value?.GetType().Name ?? "unknown", "Planning stopped on a store error."))
            .Tap(planned => EngineLog.JobPlanned(logger, jobId.Value, planned.Queued, planned.Conflicts));
    }

    private static List<CanonicalItemState> InScope(IReadOnlyList<CanonicalItemState> states, IReadOnlyList<SyncScope> scopes)
        => [.. states.Where(state => PathOf(state).Match(path => ScopeCoverage.Covers(scopes, path), () => false))];

    private static Option<RelativePath> PathOf(CanonicalItemState state) => Option.FromNullable(state.Remote?.Path ?? state.Local?.Path ?? state.Known?.Path);

    internal static HashSet<ItemId> BusyItems(IReadOnlyList<Operation> existing)
        => [.. existing.Where(operation => operation.Status is OperationStatus.Pending or OperationStatus.Running or OperationStatus.DeadLetter).Select(operation => operation.ItemId)];

    private static BootstrapMode BootstrapModeFor(SyncJob job, IReadOnlyList<ItemId> known, bool hasOperations)
        => known.Count == 0 && !hasOperations ? job.BootstrapMode : BootstrapMode.Merge;

    private static ConflictType ToConflictType(ConflictReason reason) => conflictTypes[reason];

    private async Task<Result<PlanSummary, StoreError>> PlanAllAsync(PlanContext plan, IReadOnlyList<ItemId> itemIds, CancellationToken cancellationToken)
    {
        var outcome = await itemIds.Chunk(options.PageSize).FoldAsync(new PlanSummary(0, 0), async (total, page) => (await PlanPageAsync(plan, page, cancellationToken)).Map(summary => new PlanSummary(total.Queued + summary.Queued, total.Conflicts + summary.Conflicts)));

        if (outcome.Match(total => total.Conflicts > 0, _ => true)) await SyncMetrics.Shared.RefreshOpenConflictsAsync(outputs.Conflicts, cancellationToken);

        return outcome;
    }

    private async Task<Result<PlanSummary, StoreError>> PlanPageAsync(PlanContext plan, IReadOnlyCollection<ItemId> page, CancellationToken cancellationToken)
        => await plan.Candidates.StatesAsync(inputs.Items, inputs.Known, plan.JobId, page, cancellationToken) switch
        {
            Ok<IReadOnlyList<CanonicalItemState>, StoreError> states => await SaveAsync(BatchOf(plan.JobId, plan.Mode, InScope(states.Value, plan.Scopes), plan.Busy, cancellationToken), cancellationToken),
            Fail<IReadOnlyList<CanonicalItemState>, StoreError> fail => new Fail<PlanSummary, StoreError>(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    private PlanBatch BatchOf(SyncJobId jobId, BootstrapMode mode, IReadOnlyList<CanonicalItemState> states, HashSet<ItemId> busy, CancellationToken cancellationToken)
    {
        var forgotten = new List<ItemId>();
        var work = new List<PlannedWork>();
        var conflicts = new List<PlannedConflict>();

        foreach (var state in states)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var item = WorkflowTelemetry.StartItemPlan(jobId, state.ItemId);
            if (IsGone(state, busy))
            {
                forgotten.Add(state.ItemId);
                continue;
            }

            switch (Decide(mode, state))
            {
                case Resolved resolved:
                    work.AddRange(WorkFor(jobId, state, resolved, busy, Option.None<OperationPriority>()));
                    break;
                case Conflicted when busy.Contains(state.ItemId):
                    break;
                case Conflicted conflicted:
                    conflicts.Add(ConflictFor(jobId, state, conflicted));
                    break;
            }
        }

        return new PlanBatch(jobId, forgotten, work, conflicts);
    }

    private static bool IsGone(CanonicalItemState state, HashSet<ItemId> busy) => state is { Known: not null, Local: null, Remote: null } && !busy.Contains(state.ItemId);

    private SyncDecision Decide(BootstrapMode mode, CanonicalItemState state)
    {
        using var span = WorkflowTelemetry.StartReconcile();

        return mode != BootstrapMode.Merge && state.Known is null ? BootstrapResolver.Resolve(mode, state) : reconciler.Reconcile(state);
    }

    internal async Task<Result<PlanSummary, StoreError>> QueueAsync(SyncJobId jobId, CanonicalItemState state, Resolved decision, HashSet<ItemId> busy, Option<OperationPriority> priority, CancellationToken cancellationToken)
        => await SaveAsync(new PlanBatch(jobId, [], WorkFor(jobId, state, decision, busy, priority), []), cancellationToken);

    private IReadOnlyList<PlannedWork> WorkFor(SyncJobId jobId, CanonicalItemState state, Resolved decision, HashSet<ItemId> busy, Option<OperationPriority> priority)
    {
        var plan = OperationPlanner.Plan(state, decision);
        if (plan.Operations.Count == 0 || busy.Contains(state.ItemId)) return [];

        using var planning = WorkflowTelemetry.StartOperationPlan(jobId, state.ItemId);
        var now = timeProvider.GetUtcNow();
        var operations = plan.Operations
            .Select((planned, index) => new Operation(new OperationId(Guid.NewGuid()), jobId, state.ItemId, planned.Type, priority.GetValueOrDefault(planned.Priority), OperationStatus.Pending, 0, now, null, now.AddTicks(index), planning?.Id))
            .ToList();
        foreach (var operation in operations) WorkflowTelemetry.StartPublish(operation)?.Dispose();
        busy.Add(state.ItemId);

        return [new PlannedWork(operations, plan.Known.ToNullable())];
    }

    private PlannedConflict ConflictFor(SyncJobId jobId, CanonicalItemState state, Conflicted decision)
    {
        var conflict = new Conflict(new ConflictId(Guid.NewGuid()), jobId, state.ItemId, ToConflictType(decision.Reason), ConflictStatus.Open, timeProvider.GetUtcNow());
        var payload = JsonSerializer.Serialize(new { conflictId = conflict.Id.Value, syncJobId = conflict.SyncJobId.Value, itemId = conflict.ItemId.Value, type = conflict.Type.ToString() });

        return new PlannedConflict(conflict, new JournalEntry(Guid.NewGuid(), conflict.CreatedUtc, ConflictDetectedEvent, conflict.Id.Value, payload));
    }

    private async Task<Result<PlanSummary, StoreError>> SaveAsync(PlanBatch batch, CancellationToken cancellationToken)
        => batch.IsEmpty ? new Ok<PlanSummary, StoreError>(new PlanSummary(0, 0)) : await outputs.Plans.SaveAsync(batch, cancellationToken) switch
        {
            Ok<IReadOnlyList<ConflictId>, StoreError> stored => await AnnounceAsync(batch, [.. stored.Value], cancellationToken),
            Fail<IReadOnlyList<ConflictId>, StoreError> fail => new Fail<PlanSummary, StoreError>(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    private async Task<Result<PlanSummary, StoreError>> AnnounceAsync(PlanBatch batch, HashSet<ConflictId> stored, CancellationToken cancellationToken)
    {
        var operations = batch.Work.SelectMany(work => work.Operations).ToList();
        foreach (var operation in operations) OperationLog.Queued(logger, operation.Id.Value, operation.Type.ToString(), operation.ItemId.Value, batch.JobId.Value);

        var detected = batch.Conflicts.Select(planned => planned.Conflict).Where(conflict => stored.Contains(conflict.Id)).ToList();
        foreach (var conflict in detected)
        {
            SyncLog.ConflictDetected(logger, conflict.Id.Value, conflict.ItemId.Value, conflict.SyncJobId.Value, conflict.Type.ToString());
            await outputs.ConflictEvents.DetectedAsync(conflict, cancellationToken);
        }

        return new Ok<PlanSummary, StoreError>(new PlanSummary(operations.Count, detected.Count));
    }

    private sealed record PlanContext(SyncJobId JobId, BootstrapMode Mode, ItemNeighbourhood.IndexedCandidates Candidates, IReadOnlyList<SyncScope> Scopes, HashSet<ItemId> Busy);
}
