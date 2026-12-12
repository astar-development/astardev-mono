using System.Diagnostics;
using AStarDev.FunctionalParadigm;

namespace AStarDev.PhotoManager.Application;

/// <summary>
/// Starts the photo manager on the memories, with <c>--show memories</c>, such as when a notification from a headless run is clicked.
/// The program starts with an argument list, never through a shell. A photo manager already open is not reused: it opens a second window.
/// </summary>
internal static class MemoriesLaunch
{
    private const string ShowOption = "--show";
    private const string MemoriesValue = "memories";

    /// <summary>Whether the command line asks to open on the memories.</summary>
    /// <param name="args">The command-line arguments.</param>
    public static bool ShowsMemories(IReadOnlyList<string> args)
        => args.Zip(args.Skip(1)).Any(pair => pair.First == ShowOption && pair.Second == MemoriesValue);

    /// <summary>How to start <paramref name="program"/> on the memories.</summary>
    /// <param name="program">The photo manager's executable.</param>
    public static ProcessStartInfo StartInfo(string program)
    {
        var start = new ProcessStartInfo(program) { UseShellExecute = false };
        start.ArgumentList.Add(ShowOption);
        start.ArgumentList.Add(MemoriesValue);

        return start;
    }

    /// <summary>Starts this executable on the memories and does not wait for it.</summary>
    /// <returns><see cref="Unit"/>; or why it could not start.</returns>
    public static Result<Unit, string> Start()
        => Try.Run(() =>
        {
            using var process = Process.Start(StartInfo(Environment.ProcessPath ?? throw new InvalidOperationException("The photo manager's executable is unknown.")));

            return Unit.Instance;
        }).ToResult(exception => exception.Message);
}
