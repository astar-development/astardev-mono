using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.Classification.Engine;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoManager.Classification;

/// <summary>Tags the files that are new or renamed since they were last classified. A file stays pending until its tags are stored, so a failure only delays it.</summary>
/// <param name="store">Holds the pending files and their tags.</param>
/// <param name="vocabulary">The terms to look for.</param>
/// <param name="classifier">Finds a file's terms.</param>
/// <param name="logger">Receives failures, never paths.</param>
/// <param name="enabled">Whether to classify at all; while off, files stay pending.</param>
internal sealed class PendingFileClassifier(ClassificationStore store, ClassificationVocabularyProvider vocabulary, FileClassifier classifier, ILogger<PendingFileClassifier> logger, bool enabled)
{
    /// <summary>The configuration key that switches classification on. Off until CloudSync's terms and tags have been copied, so nothing is classified twice.</summary>
    public const string EnabledKey = "Classification:Enabled";

    private const int BatchSize = 1000;
    private const int MaxAttempts = 3;

    /// <summary>Classifies every pending file, or logs why it could not and leaves the rest for the next run. Only cancellation is thrown.</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        while (enabled)
        {
            var pending = await store.PendingFilesAsync(BatchSize, cancellationToken);
            if (pending is Ok<IReadOnlyList<ClassifiableFile>, ClassificationError> { Value.Count: 0 }) return;
            if (await pending.BindAsync(files => ClassifyAsync(files, cancellationToken)) is not Fail<Unit, ClassificationError> failed) continue;

            ClassificationLog.FilesNotClassified(logger, failed.Error.Reason);

            return;
        }
    }

    private async Task<Result<Unit, ClassificationError>> ClassifyAsync(IReadOnlyList<ClassifiableFile> files, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            var generation = store.Generation;
            var stored = await vocabulary.GetAsync(cancellationToken).BindAsync(terms => store.ReplaceAutomaticTagsAsync(classifier.TermsOf(files, terms), cancellationToken));
            if (stored is Fail<Unit, ClassificationError> || store.Generation == generation || attempt == MaxAttempts) return stored;
        }
    }
}
