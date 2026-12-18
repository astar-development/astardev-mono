using System.Diagnostics;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.UI.Startup;

/// <summary>Runs <c>systemctl --user</c>, so tests can fake it and never change the user's own units.</summary>
internal interface ISystemctl
{
    /// <summary>Runs <c>systemctl --user</c> with <paramref name="arguments"/>, each passed whole, and waits for it to exit.</summary>
    /// <param name="arguments">The arguments after <c>--user</c>; never parsed by a shell.</param>
    /// <param name="cancellationToken">Cancelling abandons the wait.</param>
    /// <returns><see cref="Unit"/> when it exits with 0; or why it could not start, or its exit code and error output.</returns>
    Task<Result<Unit, string>> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken);
}

/// <summary>Runs the real <c>systemctl --user</c> with an argument list, never through a shell.</summary>
internal sealed class Systemctl : ISystemctl
{
    private const string Program = "systemctl";

    /// <inheritdoc/>
    public async Task<Result<Unit, string>> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(Program) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
        start.ArgumentList.Add("--user");
        foreach (var argument in arguments) start.ArgumentList.Add(argument);

        var ran = await Try.RunAsync(async token =>
        {
            using var process = Process.Start(start) ?? throw new InvalidOperationException($"{Program} did not start.");
            var output = process.StandardOutput.ReadToEndAsync(token);
            var error = process.StandardError.ReadToEndAsync(token);
            await process.WaitForExitAsync(token);
            _ = await output;

            return (process.ExitCode, Error: (await error).Trim());
        }, cancellationToken).ToResultAsync(exception => exception.Message);

        return ran.Bind(exited => exited.ExitCode == 0
            ? Result.Success<Unit, string>(Unit.Instance)
            : Result.Failure<Unit, string>($"{Program} exited with code {exited.ExitCode}: {exited.Error}"));
    }
}
