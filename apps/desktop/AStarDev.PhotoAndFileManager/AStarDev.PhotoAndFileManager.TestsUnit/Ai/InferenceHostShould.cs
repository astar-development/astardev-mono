using AStarDev.PhotoAndFileManager.Ai;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Ai;

public sealed class InferenceHostShould
{
    /// <summary>A one-node model that doubles a float vector; see <c>Fixtures/make_tiny_model.py</c>.</summary>
    public static readonly string TinyModel = Path.Combine(AppContext.BaseDirectory, "Ai", "Fixtures", "tiny.onnx");

    [Fact]
    public void run_a_model_on_the_cpu()
    {
        using var host = new InferenceHost(1);

        Double(host, [1f, 2f, 3f]).ShouldBe([2f, 4f, 6f]);
    }

    [Fact]
    public void make_one_session_per_model_and_keep_it()
    {
        using var host = new InferenceHost(2);

        host.Session(TinyModel).ShouldBeSameAs(host.Session(TinyModel));
    }

    [Fact]
    public void use_at_least_one_thread()
    {
        using var host = new InferenceHost(0);

        host.Threads.ShouldBe(1);
        InferenceHost.DefaultThreads.ShouldBe(Math.Max(1, Environment.ProcessorCount / 4));
    }

    [Fact]
    public void refuse_a_file_that_is_not_a_model()
    {
        var path = Path.Combine(Path.GetTempPath(), $"not-a-model-{Guid.NewGuid():N}.onnx");
        File.WriteAllText(path, "not a model");
        using var host = new InferenceHost(1);

        try
        {
            _ = Should.Throw<OnnxRuntimeException>(() => host.Session(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    internal static float[] Double(InferenceHost host, float[] values)
    {
        using var results = host.Session(TinyModel).Run([NamedOnnxValue.CreateFromTensor("input", new DenseTensor<float>(values, [values.Length]))]);

        return [.. results.Single().AsEnumerable<float>()];
    }
}
