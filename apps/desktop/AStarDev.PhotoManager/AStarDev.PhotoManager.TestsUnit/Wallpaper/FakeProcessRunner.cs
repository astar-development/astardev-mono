using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.Wallpaper;

namespace AStarDev.PhotoManager.TestsUnit.Wallpaper;

/// <summary>Records the programs it is asked to run and runs none of them, so no test ever changes this machine's wallpaper or needs ffmpeg.</summary>
internal sealed class FakeProcessRunner : IProcessRunner
{
    public List<(string Program, IReadOnlyList<string> Arguments)> Runs { get; } = [];

    public string? FailWith { get; set; }

    /// <summary>Answers <see cref="ReadAsync"/>: what the program writes, or why it failed; empty output when not set.</summary>
    public Func<string, IReadOnlyList<string>, Result<string, string>>? Respond { get; set; }

    public async Task<Result<Unit, string>> RunAsync(string program, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
        => (await ReadAsync(program, arguments, cancellationToken)).Map(_ => Unit.Instance);

    public Task<Result<string, string>> ReadAsync(string program, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        Runs.Add((program, [.. arguments]));
        if (FailWith is not null) return Task.FromResult(Result.Failure<string, string>(FailWith));

        return Task.FromResult(Respond?.Invoke(program, arguments) ?? Result.Success<string, string>(string.Empty));
    }
}
