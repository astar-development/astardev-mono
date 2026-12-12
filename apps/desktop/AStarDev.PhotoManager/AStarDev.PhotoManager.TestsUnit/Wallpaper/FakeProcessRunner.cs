using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.Wallpaper;

namespace AStarDev.PhotoManager.TestsUnit.Wallpaper;

/// <summary>Records the programs it is asked to run and runs none of them, so no test ever changes this machine's wallpaper.</summary>
internal sealed class FakeProcessRunner : IProcessRunner
{
    public List<(string Program, IReadOnlyList<string> Arguments)> Runs { get; } = [];

    public string? FailWith { get; set; }

    public Task<Result<Unit, string>> RunAsync(string program, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        Runs.Add((program, [.. arguments]));

        return Task.FromResult(FailWith is null ? Result.Success<Unit, string>(Unit.Instance) : Result.Failure<Unit, string>(FailWith));
    }
}
