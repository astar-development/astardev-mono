using System.Diagnostics;
using AStarDev.FunctionalParadigm;

namespace AStarDev.PhotoAndFileManager.Wallpaper;

/// <summary>Runs a program and waits for it; tests stand in for it, so they never change the desktop.</summary>
internal interface IProcessRunner
{
    /// <summary>Runs <paramref name="program"/> with <paramref name="arguments"/>, each passed whole, and waits for it to exit.</summary>
    /// <param name="program">The program, found on the <c>PATH</c>.</param>
    /// <param name="arguments">The arguments; never parsed by a shell.</param>
    /// <returns><see cref="Unit"/> when it exits with 0; or why it could not start, or its exit code and error output.</returns>
    Task<Result<Unit, string>> RunAsync(string program, IReadOnlyList<string> arguments, CancellationToken cancellationToken);

    /// <summary>Runs <paramref name="program"/> like <see cref="RunAsync"/> and returns what it wrote to its standard output.</summary>
    /// <returns>The output when it exits with 0; or why it could not start, or its exit code and error output.</returns>
    Task<Result<string, string>> ReadAsync(string program, IReadOnlyList<string> arguments, CancellationToken cancellationToken);
}

/// <summary>Runs programs directly with an argument list, never through a shell, so no argument is split or expanded.</summary>
internal sealed class ProcessRunner : IProcessRunner
{
    /// <inheritdoc/>
    public async Task<Result<Unit, string>> RunAsync(string program, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
        => (await ReadAsync(program, arguments, cancellationToken)).Map(_ => Unit.Instance);

    /// <inheritdoc/>
    public async Task<Result<string, string>> ReadAsync(string program, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);

        var ran = await Try.RunAsync(async token =>
        {
            using var process = Process.Start(start) ?? throw new InvalidOperationException($"{program} did not start.");
            var output = process.StandardOutput.ReadToEndAsync(token);
            var error = process.StandardError.ReadToEndAsync(token);
            await process.WaitForExitAsync(token);

            return (process.ExitCode, Output: await output, Error: (await error).Trim());
        }, cancellationToken).ToResultAsync(exception => exception.Message);

        return ran.Bind(exited => exited.ExitCode == 0
            ? Result.Success<string, string>(exited.Output)
            : Result.Failure<string, string>($"{program} exited with code {exited.ExitCode}: {exited.Error}"));
    }
}
