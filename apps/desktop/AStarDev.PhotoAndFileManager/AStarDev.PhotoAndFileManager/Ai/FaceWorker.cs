using System.Runtime.InteropServices;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Duplicates;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Photos;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace AStarDev.PhotoAndFileManager.Ai;

/// <summary>
/// Finds the faces in every photo on disk not done yet, or done by another <see cref="Version"/>, in the background: YuNet finds them, SFace turns each into an embedding,
/// and each is kept in the photo index with its box, landmarks, score and sharpness. Faces too small or too blurred to recognise are left out.
/// It waits for the perceptual hash, which tells it whether the photo can be decoded; a photo that could not be hashed is skipped with the same reason.
/// See <see cref="ModelStageWorker"/> for downloading the models, batching, pausing and resuming.
/// </summary>
/// <param name="database">The photo index database.</param>
/// <param name="store">Downloads and keeps the models.</param>
/// <param name="host">Runs the models.</param>
/// <param name="threads">How many photos are done at once; clamped to 1 or 2.</param>
/// <param name="time">Drives the idle interval.</param>
/// <param name="logger">Receives counts and failures, never paths.</param>
internal sealed class FaceWorker(PhotoDatabase database, ModelStore store, InferenceHost host, int threads, TimeProvider time, ILogger<FaceWorker> logger)
    : ModelStageWorker(database, store, host, threads, time, photo => photo.PerceptualHashState != ProcessingState.Pending
        && (photo.FaceState == ProcessingState.Pending || (photo.FaceState == ProcessingState.Done && photo.FaceVersion != Version)))
{
    /// <summary>The configuration key that sets how many photos are done at once: 1 or 2.</summary>
    public const string ThreadsKey = "Ai:FaceThreads";

    /// <summary>The models and settings that find faces; bump it when any changes, and every photo is done again.</summary>
    public const string Version = "yunet-2023mar+sface-2021dec/1";

    /// <summary>The longer side the photo is decoded at: large enough that a face in a group photo still fills SFace's square.</summary>
    public const int DecodeEdge = 1280;

    /// <summary>The shortest side, in pixels of the decoded photo, below which a face is too small to recognise.</summary>
    public const float MinimumFacePixels = 40;

    /// <summary>The sharpness of the aligned face below which it is too blurred to recognise.</summary>
    public const double MinimumSharpness = 15;

    /// <inheritdoc/>
    public override IReadOnlyList<AiModel> Models => [AiModels.FaceDetector, AiModels.FaceRecogniser];

    /// <summary>Finds the faces worth recognising in <paramref name="image"/>, with positions as fractions of its size.</summary>
    /// <param name="detector">YuNet's session.</param>
    /// <param name="recogniser">SFace's session.</param>
    /// <param name="image">The upright photo, decoded at <see cref="DecodeEdge"/>.</param>
    public static List<PhotoFace> Find(Microsoft.ML.OnnxRuntime.InferenceSession detector, Microsoft.ML.OnnxRuntime.InferenceSession recogniser, SKImage image)
    {
        var faces = new List<PhotoFace>();
        foreach (var face in FaceDetector.Detect(detector, image).Where(face => Math.Min(face.Box.Width, face.Box.Height) >= MinimumFacePixels))
        {
            using var aligned = FaceRecogniser.Align(image, face);
            if (Sharpness.Measure(aligned) is not Option<double>.Some { Value: var sharpness } || sharpness < MinimumSharpness) continue;

            var (width, height) = ((float)image.Width, (float)image.Height);
            float[] landmarks = [.. face.Landmarks.SelectMany(point => new[] { point.X / width, point.Y / height })];
            faces.Add(new PhotoFace
            {
                Id = Guid.NewGuid(), Left = face.Box.Left / width, Top = face.Box.Top / height, Width = face.Box.Width / width, Height = face.Box.Height / height,
                Landmarks = MemoryMarshal.AsBytes(landmarks.AsSpan()).ToArray(), Score = face.Score, Sharpness = (float)sharpness,
                Embedding = Embedding.ToBytes(FaceRecogniser.Embed(recogniser, aligned))
            });
        }

        return faces;
    }

    /// <inheritdoc/>
    protected override Result<Unit, string> Load()
    {
        _ = Host.Session(PathOf(AiModels.FaceDetector));
        _ = Host.Session(PathOf(AiModels.FaceRecogniser));

        return Unit.Instance;
    }

    /// <inheritdoc/>
    protected override Func<Photo, PhotoIndexDbContext, bool> Process(Photo photo)
    {
        if (photo.PerceptualHashState != ProcessingState.Done) return Done(ProcessingState.Skipped, photo.PerceptualHashFailure ?? "The photo cannot be decoded here.", []);
        if (PhotoRenderer.Upright(photo.LocalPath!, photo.Orientation, DecodeEdge) is not Option<SKImage>.Some upright) return Done(ProcessingState.Failed, "The file could not be decoded.", []);

        using var image = upright.Value;

        return Try.Run(() => Find(Host.Session(PathOf(AiModels.FaceDetector)), Host.Session(PathOf(AiModels.FaceRecogniser)), image))
            .Match(faces => Done(ProcessingState.Done, null, faces), exception => Done(ProcessingState.Failed, exception.Message, []));
    }

    /// <inheritdoc/>
    protected override void LogBatch(int done, int notDone) => AiLog.FaceBatchCommitted(logger, done, notDone);

    /// <inheritdoc/>
    protected override void LogFailure(string reason) => AiLog.FaceFailed(logger, reason);

    // Replaces the photo's faces: those found before belong to an older file or version.
    private static Func<Photo, PhotoIndexDbContext, bool> Done(ProcessingState state, string? reason, List<PhotoFace> faces)
        => (row, context) =>
        {
            (row.FaceState, row.FaceFailure, row.FaceVersion) = (state, reason, state == ProcessingState.Done ? Version : null);
            context.Faces.RemoveRange([.. context.Faces.Where(face => face.ItemId == row.ItemId)]);
            foreach (var face in faces) face.ItemId = row.ItemId;
            context.Faces.AddRange(faces);

            return state == ProcessingState.Done;
        };
}
