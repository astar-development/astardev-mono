using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Photos;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace AStarDev.PhotoAndFileManager.Ai;

/// <summary>
/// Computes the CLIP embedding of every photo on disk that has none yet, or one made by another <see cref="Version"/>, in the background, and keeps it in the photo index.
/// It waits for the perceptual hash, which tells it whether the photo can be decoded: a photo that could not be hashed is skipped with the same reason.
/// See <see cref="ModelStageWorker"/> for downloading the model, batching, pausing and resuming.
/// </summary>
/// <param name="database">The photo index database.</param>
/// <param name="store">Downloads and keeps the model.</param>
/// <param name="host">Runs the model.</param>
/// <param name="threads">How many photos are embedded at once; clamped to 1 or 2.</param>
/// <param name="time">Drives the idle interval.</param>
/// <param name="logger">Receives counts and failures, never paths.</param>
internal sealed class ClipEmbeddingWorker(PhotoDatabase database, ModelStore store, InferenceHost host, int threads, TimeProvider time, ILogger<ClipEmbeddingWorker> logger)
    : ModelStageWorker(database, store, host, threads, time, photo => photo.PerceptualHashState != ProcessingState.Pending
        && (photo.ClipState == ProcessingState.Pending || (photo.ClipState == ProcessingState.Done && photo.ClipVersion != Version)))
{
    /// <summary>The configuration key that sets how many photos are embedded at once: 1 or 2.</summary>
    public const string ThreadsKey = "Ai:ClipThreads";

    /// <summary>The model and preprocessing that make the embeddings; bump it when either changes, and every photo is embedded again.</summary>
    public const string Version = "clip-vit-b32-q8/1";

    /// <inheritdoc/>
    public override IReadOnlyList<AiModel> Models => [AiModels.ClipImage];

    /// <inheritdoc/>
    protected override Result<Unit, string> Load()
    {
        _ = Host.Session(PathOf(AiModels.ClipImage));

        return Unit.Instance;
    }

    /// <inheritdoc/>
    protected override Func<Photo, PhotoIndexDbContext, bool> Process(Photo photo)
    {
        if (photo.PerceptualHashState != ProcessingState.Done) return NotDone(ProcessingState.Skipped, photo.PerceptualHashFailure ?? "The photo cannot be decoded here.");
        if (PhotoRenderer.Upright(photo.LocalPath!, photo.Orientation, ClipImageEncoder.DecodeEdge(photo.Width, photo.Height)) is not Option<SKImage>.Some upright)
        {
            return NotDone(ProcessingState.Failed, "The file could not be decoded.");
        }

        using var image = upright.Value;
        var embedded = Try.Run(() => Embedding.ToBytes(ClipImageEncoder.Embed(Host.Session(PathOf(AiModels.ClipImage)), image)));
        if (embedded is Failure<byte[]> failed) return NotDone(ProcessingState.Failed, failed.Exception.Message);

        var vector = ((Success<byte[]>)embedded).Value;

        return (row, context) =>
        {
            (row.ClipState, row.ClipFailure, row.ClipVersion, row.TagVocabulary) = (ProcessingState.Done, null, Version, null);
            var stored = context.PhotoEmbeddings.Find(row.ItemId);
            if (stored is null) _ = context.PhotoEmbeddings.Add(new PhotoEmbedding { ItemId = row.ItemId, Vector = vector });
            else stored.Vector = vector;

            return true;
        };
    }

    /// <inheritdoc/>
    protected override void LogBatch(int done, int notDone) => AiLog.ClipBatchCommitted(logger, done, notDone);

    /// <inheritdoc/>
    protected override void LogFailure(string reason) => AiLog.ClipFailed(logger, reason);

    private static Func<Photo, PhotoIndexDbContext, bool> NotDone(ProcessingState state, string reason)
        => (row, context) =>
        {
            (row.ClipState, row.ClipFailure, row.ClipVersion, row.TagVocabulary) = (state, reason, null, null);
            if (context.PhotoEmbeddings.Find(row.ItemId) is { } stale) _ = context.PhotoEmbeddings.Remove(stale);

            return false;
        };
}
