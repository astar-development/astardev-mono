using AStarDev.CloudSync.Classification;
using AStarDev.CloudSync.Classification.Vocabularies;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.Classification.Reclassification;

/// <summary>Reclassifies every stored file a page at a time. When the vocabulary changes during a run, the run starts over, up to three times, so it ends on the current vocabulary.</summary>
/// <param name="vocabulary">Supplies the vocabulary and reports when it changed.</param>
/// <param name="pass">Classifies every file once.</param>
/// <param name="history">Remembers the finished runs.</param>
/// <param name="logger">Reports the outcome without paths or terms.</param>
internal sealed class ClassificationReclassifier(IClassificationVocabularyProvider vocabulary, ReclassificationPass pass, ReclassifyRunHistory history, ILogger<ClassificationReclassifier> logger) : IClassificationReclassifier, IDisposable
{
    private const int MaxPasses = 3;

    private readonly SemaphoreSlim gate = new(1, 1);

    /// <inheritdoc />
    public void Dispose() => gate.Dispose();

    /// <inheritdoc />
    public async Task<ReclassifyOutcome> StartAsync(IProgress<ReclassifyProgress> progress, CancellationToken cancellationToken)
    {
        if (!await gate.WaitAsync(0, cancellationToken).ConfigureAwait(false)) return new ReclassifyAlreadyRunning();

        try
        {
            return Report(await RunAsync(progress, cancellationToken).ConfigureAwait(false));
        }
        finally
        {
            gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task<ReclassifyOutcome> StartIfStaleAsync(IProgress<ReclassifyProgress> progress, CancellationToken cancellationToken)
    {
        if (await history.IsCurrentAsync(cancellationToken).ConfigureAwait(false) is not Ok<bool, ClassificationError> current) return new ReclassifyFailed(nameof(StorageFailed));

        return current.Value ? new ReclassifyNotNeeded() : await StartAsync(progress, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task WaitUntilIdleAsync(CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        gate.Release();
    }

    private ReclassifyOutcome Report(ReclassifyOutcome outcome)
    {
        switch (outcome.Value)
        {
            case ReclassifyCompleted completed:
                ClassificationLog.ReclassifyCompleted(logger, completed.FilesClassified);
                break;
            case ReclassifyFailed failed:
                ClassificationLog.ReclassifyFailed(logger, failed.Reason);
                break;
        }

        return outcome;
    }

    private async Task<ReclassifyOutcome> RunAsync(IProgress<ReclassifyProgress> progress, CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= MaxPasses; attempt++)
        {
            var generation = vocabulary.Generation;
            var outcome = await PassAsync(progress, cancellationToken).ConfigureAwait(false);
            if (outcome.Value is not ReclassifyCompleted || vocabulary.Generation == generation || attempt == MaxPasses) return await history.RecordAsync(outcome, cancellationToken).ConfigureAwait(false);
        }

        return new ReclassifyFailed("No pass ran");
    }

    private async Task<ReclassifyOutcome> PassAsync(IProgress<ReclassifyProgress> progress, CancellationToken cancellationToken)
    {
        var loaded = await vocabulary.GetAsync(cancellationToken).ConfigureAwait(false);
        if (loaded is not Ok<ClassificationVocabulary, ClassificationError> current) return new ReclassifyFailed("The vocabulary could not be loaded");

        return await pass.ClassifyAllAsync(current.Value, progress, cancellationToken).ConfigureAwait(false);
    }
}
