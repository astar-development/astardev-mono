using System.Text.Json;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.SyncEngine;

/// <summary>Journals what the user decided about a conflict and announces a resolution.</summary>
/// <param name="journal">Stores the decision.</param>
/// <param name="conflictEvents">Hears of every resolution.</param>
/// <param name="timeProvider">Stamps the decision.</param>
internal sealed class ResolutionRecorder(IEventJournal journal, IConflictEventSink conflictEvents, TimeProvider timeProvider)
{
    private const string ResolvedEvent = "ConflictResolved";
    private const string DeferredEvent = "ConflictDeferred";

    /// <summary>Journals <c>ConflictResolved</c> and announces it, or journals <c>ConflictDeferred</c> and announces nothing.</summary>
    /// <param name="conflict">The conflict, already carrying its new status.</param>
    /// <param name="choice">What the user chose.</param>
    /// <param name="copy">Where keep both copied the local file, if it did.</param>
    /// <param name="cancellationToken">Cancelling abandons the record and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>Success, or <see cref="ResolutionStoreFailed"/> when the journal cannot be written, in which case nothing is announced.</returns>
    public async Task<Result<Unit, ResolutionError>> RecordAsync(Conflict conflict, ConflictResolution choice, Option<RelativePath> copy, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var payload = JsonSerializer.Serialize(new { conflictId = conflict.Id.Value, syncJobId = conflict.SyncJobId.Value, itemId = conflict.ItemId.Value, type = conflict.Type.ToString(), resolution = choice.ToString(), copyPath = copy is Option<RelativePath>.Some path ? path.Value.Value : null });
        var entry = new JournalEntry(Guid.NewGuid(), now, choice == ConflictResolution.Defer ? DeferredEvent : ResolvedEvent, conflict.Id.Value, payload);
        if (await journal.AppendAsync(entry, cancellationToken) is Fail<Unit, StoreError> failure) return new Fail<Unit, ResolutionError>(new ResolutionStoreFailed(failure.Error));

        if (choice != ConflictResolution.Defer) await conflictEvents.ResolvedAsync(conflict, choice.ToString(), now, cancellationToken);

        return new Ok<Unit, ResolutionError>(Unit.Instance);
    }
}
