using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification.Engine;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.Classification;

/// <summary>How a reclassify ended.</summary>
internal enum ReclassifyOutcome
{
    /// <summary>It went through every file.</summary>
    Completed,

    /// <summary>One was already running, so this one did not start.</summary>
    AlreadyRunning,

    /// <summary>The last one that finished used the current seed.</summary>
    NotNeeded,

    /// <summary>It stopped early; the log says why.</summary>
    Failed
}

/// <summary>Works out the automatic tags of every file again, in batches, leaving user tags alone. Only one run is active at a time.</summary>
/// <param name="store">Holds the files and their tags.</param>
/// <param name="vocabulary">The terms to look for.</param>
/// <param name="classifier">Finds a file's terms.</param>
/// <param name="time">Says when a run finished and paces the batches.</param>
/// <param name="logger">Receives counts and failures, never paths.</param>
/// <param name="batchSize">How many files are classified and stored together.</param>
internal sealed class Reclassifier(
    ClassificationStore store, ClassificationVocabularyProvider vocabulary, FileClassifier classifier, TimeProvider time, ILogger<Reclassifier> logger, int batchSize = 1000) : IDisposable
{
    private const int MaxPasses = 3;

    // Lets other writers in between two batches.
    private static readonly TimeSpan BatchDelay = TimeSpan.FromMilliseconds(25);

    private readonly SemaphoreSlim gate = new(1, 1);
    private long filesDone;

    /// <summary>Raised when a run starts, after each batch and when it ends, on the thread that does the work.</summary>
    public event Action? Changed;

    /// <summary>Whether a run is active, whoever started it.</summary>
    public bool IsRunning => gate.CurrentCount == 0;

    /// <summary>How many files the active run has gone through in its current pass; the last run's when none is active.</summary>
    public long FilesDone => Interlocked.Read(ref filesDone);

    /// <summary>How many runs have ended, so a run too short to be seen active is still noticed.</summary>
    public int RunsEnded { get; private set; }

    /// <summary>How the last run ended; <see langword="null"/> before the first one, while one is active and after a cancelled one.</summary>
    public ReclassifyOutcome? LastOutcome { get; private set; }

    /// <summary>Reclassifies every file, starting over when a category or term changes meanwhile, up to three passes.</summary>
    /// <param name="cancellationToken">Stops after the batch under way; cancellation propagates, and the run does not count as finished.</param>
    public async Task<ReclassifyOutcome> RunAsync(CancellationToken cancellationToken)
    {
        if (!await gate.WaitAsync(0, cancellationToken)) return ReclassifyOutcome.AlreadyRunning;

        try
        {
            LastOutcome = null;
            Report(0);
            var result = await RunPassesAsync(cancellationToken).BindAsync(files => RecordAsync(files, cancellationToken));
            if (result is Fail<long, ClassificationError> failed)
            {
                ClassificationLog.ReclassifyFailed(logger, failed.Error.Reason);

                return (LastOutcome = ReclassifyOutcome.Failed).Value;
            }

            ClassificationLog.Reclassified(logger, ((Ok<long, ClassificationError>)result).Value);

            return (LastOutcome = ReclassifyOutcome.Completed).Value;
        }
        finally
        {
            RunsEnded++;
            _ = gate.Release();
            Changed?.Invoke();
        }
    }

    /// <summary>Reclassifies every file when no run ever finished, or a newer seed was applied since the last one that did.</summary>
    /// <param name="cancellationToken">Stops after the batch under way.</param>
    public async Task<ReclassifyOutcome> RunIfNeededAsync(CancellationToken cancellationToken)
    {
        var seed = await store.SeedVersionAsync(cancellationToken);
        var last = await store.LastReclassifyAsync(cancellationToken);
        var current = seed.Bind(version => last.Map(run => run is Option<ReclassifyRun>.Some finished && finished.Value.SeedVersion == version.GetValueOrDefault(string.Empty)));

        return current is Ok<bool, ClassificationError> { Value: true } ? ReclassifyOutcome.NotNeeded : await RunAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public void Dispose() => gate.Dispose();

    private async Task<Result<long, ClassificationError>> RunPassesAsync(CancellationToken cancellationToken)
    {
        for (var pass = 1; ; pass++)
        {
            var generation = store.Generation;
            var done = await vocabulary.GetAsync(cancellationToken).BindAsync(terms => ClassifyAllAsync(terms, cancellationToken));
            if (done is Fail<long, ClassificationError> || store.Generation == generation || pass == MaxPasses) return done;
        }
    }

    private async Task<Result<long, ClassificationError>> ClassifyAllAsync(ClassificationVocabulary terms, CancellationToken cancellationToken)
    {
        var done = 0L;
        Guid? after = null;
        while (true)
        {
            var page = await store.FilesAsync(after, batchSize, cancellationToken);
            if (page is not Ok<IReadOnlyList<ClassifiableFile>, ClassificationError> { Value: var files }) return ((Fail<IReadOnlyList<ClassifiableFile>, ClassificationError>)page).Error;
            if (await store.ReplaceAutomaticTagsAsync(classifier.TermsOf(files, terms), cancellationToken) is Fail<Unit, ClassificationError> failed) return failed.Error;

            done += files.Count;
            Report(done);
            if (files.Count < batchSize) return done;

            after = files[^1].ItemId;
            await Task.Delay(BatchDelay, time, cancellationToken);
        }
    }

    private void Report(long done)
    {
        _ = Interlocked.Exchange(ref filesDone, done);
        Changed?.Invoke();
    }

    private async Task<Result<long, ClassificationError>> RecordAsync(long files, CancellationToken cancellationToken)
        => (await store.SeedVersionAsync(cancellationToken)
            .BindAsync(seed => store.SaveReclassifyAsync(new ReclassifyRun(time.GetUtcNow(), seed.GetValueOrDefault(string.Empty)), cancellationToken))).Map(_ => files);
}
