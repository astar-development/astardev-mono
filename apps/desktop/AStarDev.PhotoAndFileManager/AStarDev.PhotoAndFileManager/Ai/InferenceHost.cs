using System.Collections.Concurrent;
using Microsoft.ML.OnnxRuntime;

namespace AStarDev.PhotoAndFileManager.Ai;

/// <summary>
/// Runs ONNX models on the CPU with ONNX Runtime, one session per model file, each using at most <see cref="Threads"/> threads so the desktop stays responsive.
/// Sessions are made on first use and kept; running one is safe from several threads.
/// </summary>
/// <param name="threads">How many threads one model run may use; at least 1.</param>
internal sealed class InferenceHost(int threads) : IDisposable
{
    /// <summary>The configuration key that sets how many threads one model run may use.</summary>
    public const string ThreadsKey = "Ai:Threads";

    private readonly ConcurrentDictionary<string, Lazy<InferenceSession>> sessions = new(StringComparer.Ordinal);

    /// <summary>A quarter of the processors, at least 1: the default for <see cref="ThreadsKey"/>.</summary>
    public static int DefaultThreads => Math.Max(1, Environment.ProcessorCount / 4);

    /// <summary>How many threads one model run may use.</summary>
    public int Threads { get; } = Math.Max(1, threads);

    /// <summary>The session for the model at <paramref name="modelPath"/>, made on first use.</summary>
    /// <exception cref="OnnxRuntimeException">The file is not a model ONNX Runtime can load.</exception>
    public InferenceSession Session(string modelPath)
        => sessions.GetOrAdd(modelPath, path => new Lazy<InferenceSession>(() => Load(path))).Value;

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (var session in sessions.Values.Where(session => session.IsValueCreated)) session.Value.Dispose();

        sessions.Clear();
    }

    private InferenceSession Load(string path)
    {
        using var options = new SessionOptions
        {
            IntraOpNumThreads = Threads,
            InterOpNumThreads = 1,
            ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL
        };

        return new InferenceSession(path, options);
    }
}
