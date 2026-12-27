using System.Linq.Expressions;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.PhotoIndex;

namespace AStarDev.PhotoAndFileManager.Ai;

/// <summary>
/// A background photo stage that runs AI models, such as computing CLIP embeddings or finding faces: the job pipeline every AI stage shares.
/// Before its first batch it downloads and checks <see cref="Models"/> and loads them into the <see cref="InferenceHost"/>; while offline it fails with the reason and tries again next run.
/// Queueing from the photo index, resuming after a restart, pausing and progress come from <see cref="PhotoStageWorker"/>.
/// </summary>
internal abstract class ModelStageWorker : PhotoStageWorker
{
    private readonly ModelStore store;
    private readonly Dictionary<AiModel, string> paths = [];

    /// <summary>Creates the worker.</summary>
    /// <param name="database">The photo index database.</param>
    /// <param name="store">Downloads and keeps the models.</param>
    /// <param name="host">Runs the models.</param>
    /// <param name="threads">How many photos are processed at once; clamped to 1 or 2.</param>
    /// <param name="time">Drives the idle interval.</param>
    /// <param name="pending">Which photos the stage still has to do.</param>
    protected ModelStageWorker(PhotoDatabase database, ModelStore store, InferenceHost host, int threads, TimeProvider time, Expression<Func<Photo, bool>> pending)
        : base(database, threads, time, pending)
        => (this.store, Host) = (store, host);

    /// <summary>The model files the stage needs.</summary>
    public abstract IReadOnlyList<AiModel> Models { get; }

    /// <summary>Runs the models.</summary>
    protected InferenceHost Host { get; }

    /// <summary>Where <paramref name="model"/> is on disk; only once the stage is prepared.</summary>
    protected string PathOf(AiModel model) => paths[model];

    /// <summary>Loads what the stage needs from its downloaded files, such as its model sessions, once they are all on disk.</summary>
    /// <returns><see cref="Unit"/>; or why they could not be loaded.</returns>
    protected virtual Result<Unit, string> Load() => Unit.Instance;

    /// <inheritdoc/>
    protected override async Task<Result<Unit, string>> PrepareAsync(CancellationToken cancellationToken)
    {
        foreach (var model in Models)
        {
            var ensured = await store.EnsureAsync(model, cancellationToken);
            if (ensured is Fail<string, string> failed) return failed.Error;

            paths[model] = ((Ok<string, string>)ensured).Value;
        }

        return Try.Run(Load).Match(loaded => loaded, exception => (Result<Unit, string>)$"The AI models could not be loaded: {exception.Message}");
    }
}
