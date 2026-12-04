using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Classification.Engine;
using AStarDev.CloudSync.Classification.Vocabularies;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Classification.Reclassification;

/// <summary>Classifies every stored file once against one vocabulary, a page at a time.</summary>
/// <param name="files">Lists the stored files.</param>
/// <param name="links">Stores the automatic links.</param>
/// <param name="classifier">Classifies one path.</param>
/// <param name="options">Page size and pause between batches.</param>
/// <param name="time">Waits between batches.</param>
internal sealed class ReclassificationPass(IClassifiableFileSource files, IFileClassificationStore links, FileClassifier classifier, ReclassifyOptions options, TimeProvider time)
{
    /// <summary>Replaces the automatic links of every file, reporting how many are done after each page.</summary>
    /// <param name="vocabulary">The vocabulary to classify against.</param>
    /// <param name="progress">Hears the number of files done after each page.</param>
    /// <param name="cancellationToken">Cancelling stops between reads, writes and pauses and surfaces as <see cref="OperationCanceledException"/>; pages already written stay.</param>
    /// <returns><see cref="ReclassifyCompleted"/> with the number of files, or <see cref="ReclassifyFailed"/> when the files cannot be read or the links cannot be written.</returns>
    public async Task<ReclassifyOutcome> ClassifyAllAsync(ClassificationVocabulary vocabulary, IProgress<ReclassifyProgress> progress, CancellationToken cancellationToken)
    {
        long done = 0;
        ItemId? after = null;
        while (true)
        {
            var page = await files.GetPageAsync(after, options.PageSize, cancellationToken).ConfigureAwait(false);
            if (page is not Ok<IReadOnlyList<ClassifiableFile>, ClassificationError> batch) return new ReclassifyFailed("The files could not be read");

            var updates = batch.Value.Select(file => new ItemTermLinks(file.ItemId, [.. classifier.Classify(file.Path, vocabulary).Candidates.Select(candidate => candidate.Term.Id)])).ToList();
            if ((await links.ReplaceAutoLinksAsync(updates, cancellationToken).ConfigureAwait(false)) is Fail<Unit, ClassificationError>) return new ReclassifyFailed("The links could not be written");

            done += batch.Value.Count;
            progress.Report(new ReclassifyProgress(done));
            if (batch.Value.Count < options.PageSize) return new ReclassifyCompleted(done);

            after = batch.Value[^1].ItemId;
            await Task.Delay(options.BatchDelay, time, cancellationToken).ConfigureAwait(false);
        }
    }
}
