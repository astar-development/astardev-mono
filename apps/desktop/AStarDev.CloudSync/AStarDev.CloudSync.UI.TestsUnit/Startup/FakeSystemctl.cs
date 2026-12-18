using AStarDev.CloudSync.UI.Startup;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.UI.TestsUnit.Startup;

/// <summary>Records each <c>systemctl --user</c> run instead of running it, so no test changes this machine's user units.</summary>
internal sealed class FakeSystemctl : ISystemctl
{
    /// <summary>Each run's arguments, joined by spaces, in order.</summary>
    public List<string> Runs { get; } = [];

    /// <summary>When set, every run fails with this reason.</summary>
    public string? FailWith { get; set; }

    /// <inheritdoc/>
    public Task<Result<Unit, string>> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        Runs.Add(string.Join(' ', arguments));

        return Task.FromResult(FailWith is null ? Result.Success<Unit, string>(Unit.Instance) : Result.Failure<Unit, string>(FailWith));
    }
}
