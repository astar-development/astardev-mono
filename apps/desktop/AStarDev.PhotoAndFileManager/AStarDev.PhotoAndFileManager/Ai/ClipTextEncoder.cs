using AStarDev.FunctionalParadigm;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace AStarDev.PhotoAndFileManager.Ai;

/// <summary>Turns a label, such as "a photo of a beach", into a unit-length CLIP embedding comparable with a photo's.</summary>
/// <param name="session">The text encoder's session.</param>
/// <param name="tokenizer">CLIP's tokenizer.</param>
internal sealed class ClipTextEncoder(InferenceSession session, ClipTokenizer tokenizer)
{
    /// <summary>The files the text encoder needs.</summary>
    public static readonly IReadOnlyList<AiModel> Models = [AiModels.ClipText, AiModels.ClipVocabulary, AiModels.ClipMerges];

    /// <summary>Downloads the text encoder and the tokenizer files on first use and loads them.</summary>
    /// <param name="store">Downloads and keeps the files.</param>
    /// <param name="host">Runs the model.</param>
    /// <returns>The encoder; or why a file could not be downloaded or loaded. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public static async Task<Result<ClipTextEncoder, string>> LoadAsync(ModelStore store, InferenceHost host, CancellationToken cancellationToken)
    {
        var paths = new List<string>();
        foreach (var model in Models)
        {
            var ensured = await store.EnsureAsync(model, cancellationToken);
            if (ensured is Fail<string, string> failed) return failed.Error;

            paths.Add(((Ok<string, string>)ensured).Value);
        }

        return Try.Run(() => new ClipTextEncoder(host.Session(paths[0]), ClipTokenizer.Load(paths[1], paths[2])))
            .Match(encoder => (Result<ClipTextEncoder, string>)encoder, exception => $"The CLIP text encoder could not be loaded: {exception.Message}");
    }

    /// <summary>The unit-length embedding of <paramref name="text"/>.</summary>
    public float[] Embed(string text)
    {
        var ids = tokenizer.Encode(text);
        using var results = session.Run([NamedOnnxValue.CreateFromTensor("input_ids", new DenseTensor<long>(ids, [1, ids.Length]))]);

        return Embedding.Normalise([.. results.First(result => result.Name == "text_embeds").AsEnumerable<float>()]);
    }
}
