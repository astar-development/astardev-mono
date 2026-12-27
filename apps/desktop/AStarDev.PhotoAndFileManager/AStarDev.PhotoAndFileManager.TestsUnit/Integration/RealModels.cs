using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Ai;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Integration;

/// <summary>
/// The real AI models, downloaded once into <c>PHOTOMANAGER_TEST_MODELS</c>, or <c>~/.cache/astardev-photomanager-tests/models</c>, and kept there between runs.
/// CI caches that folder, keyed on the model registry.
/// </summary>
internal static class RealModels
{
    private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan, DefaultRequestHeaders = { { "User-Agent", "AStarDev.PhotoAndFileManager.Tests" } } };

    public static ModelStore Store { get; } = new(Folder(), Http, NullLogger<ModelStore>.Instance);

    public static InferenceHost Host { get; } = new(InferenceHost.DefaultThreads);

    public static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Ai", "Fixtures", name);

    public static async Task<string> PathAsync(AiModel model) => (await Store.EnsureAsync(model, CancellationToken.None)).ShouldBeOfType<Ok<string, string>>().Value;

    private static string Folder()
        => Environment.GetEnvironmentVariable("PHOTOMANAGER_TEST_MODELS") is { Length: > 0 } folder
            ? folder
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "astardev-photomanager-tests", "models");
}
