using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification.Engine;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.Classification;

/// <summary>Tags the files that are new or renamed since they were last classified. A file stays pending until its tags are stored, so a failure only delays it.</summary>
/// <param name="store">Holds the pending files and their tags.</param>
/// <param name="vocabulary">The terms to look for.</param>
/// <param name="classifier">Finds a file's terms.</param>
/// <param name="logger">Receives failures, never paths.</param>
/// <param name="ready">Files stay pending until this is.</param>
internal sealed class PendingFileClassifier(ClassificationStore store, ClassificationVocabularyProvider vocabulary, FileClassifier classifier, ILogger<PendingFileClassifier> logger, ClassificationReady ready)
{
    private const int BatchSize = 1000;
    private const int MaxAttempts = 3;

    /// <summary>Classifies every pending file, or logs why it could not and leaves the rest for the next run. Only cancellation is thrown.</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        while (ready.IsReady)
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
