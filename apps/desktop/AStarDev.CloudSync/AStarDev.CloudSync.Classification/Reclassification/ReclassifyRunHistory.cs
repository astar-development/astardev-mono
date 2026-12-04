using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Classification.Reclassification;

/// <summary>Records finished reclassification runs against the applied seed version, and tells whether the last one still covers it.</summary>
/// <param name="runs">Remembers the last finished run.</param>
/// <param name="state">Holds the applied seed version.</param>
/// <param name="time">Stamps the run.</param>
internal sealed class ReclassifyRunHistory(IReclassifyRunStore runs, IClassificationStateStore state, TimeProvider time)
{
    /// <summary>Tells whether the last finished run used the applied seed version.</summary>
    /// <param name="cancellationToken">Cancelling abandons the read and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns><see langword="true"/> when no new run is needed, or the <see cref="ClassificationError"/> that stopped a read. Both reads are made even when the first fails.</returns>
    public async Task<Result<bool, ClassificationError>> IsCurrentAsync(CancellationToken cancellationToken)
    {
        var applied = await state.GetSeedVersionAsync(cancellationToken).ConfigureAwait(false);
        var last = await runs.GetLastCompletedAsync(cancellationToken).ConfigureAwait(false);

        return applied.Bind(seed => last.Map(run => run is Option<ReclassifyRun>.Some recorded && seed is Option<string>.Some version && recorded.Value.SeedVersion == version.Value));
    }

    /// <summary>Records a completed run; any other outcome is returned as it is.</summary>
    /// <param name="outcome">How the run ended.</param>
    /// <param name="cancellationToken">Cancelling abandons the write and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>The outcome, or <see cref="ReclassifyFailed"/> when a completed run cannot be recorded.</returns>
    public async Task<ReclassifyOutcome> RecordAsync(ReclassifyOutcome outcome, CancellationToken cancellationToken)
    {
        if (outcome.Value is not ReclassifyCompleted completed) return outcome;

        var applied = await state.GetSeedVersionAsync(cancellationToken).ConfigureAwait(false);
        var seedVersion = applied is Ok<Option<string>, ClassificationError> { Value: Option<string>.Some version } ? version.Value : string.Empty;
        var recorded = await runs.RecordCompletedAsync(new ReclassifyRun(time.GetUtcNow(), completed.FilesClassified, seedVersion), cancellationToken).ConfigureAwait(false);

        return recorded is Ok<Unit, ClassificationError> ? outcome : new ReclassifyFailed(nameof(StorageFailed));
    }
}
