using System.Diagnostics;
using AStarDev.FunctionalParadigm;

namespace AStarDev.PhotoAndFileManager.Application;

/// <summary>
/// Starts the photo and file manager on the memories, with <c>--show memories</c>, such as when a notification from a headless run is clicked.
/// The program starts with an argument list, never through a shell. A photo and file manager already open is reused: the new launch hands <see cref="ShowTarget"/> to it and exits.
/// </summary>
internal static class MemoriesLaunch
{
    private const string ShowOption = "--show";
    private const string MemoriesValue = "memories";

    /// <summary>The single-instance show target that opens the running photo and file manager on the memories.</summary>
    public const string ShowTarget = MemoriesValue;

    /// <summary>Whether the command line asks to open on the memories.</summary>
    /// <param name="args">The command-line arguments.</param>
    public static bool ShowsMemories(IReadOnlyList<string> args)
        => args.Zip(args.Skip(1)).Any(pair => pair.First == ShowOption && pair.Second == MemoriesValue);

    /// <summary>
    /// The command that runs this photo and file manager: <paramref name="processPath"/>, its executable; or, when that is <c>dotnet</c>, as with <c>dotnet AStarDev.PhotoAndFileManager.dll</c>,
    /// <c>dotnet</c> and <paramref name="assemblyPath"/>.
    /// </summary>
    /// <param name="processPath">The running process's executable, <see cref="Environment.ProcessPath"/>.</param>
    /// <param name="assemblyPath">The photo and file manager's assembly.</param>
    public static IReadOnlyList<string> SelfCommand(string processPath, string assemblyPath)
        => Path.GetFileNameWithoutExtension(processPath) == "dotnet" ? [processPath, assemblyPath] : [processPath];

    /// <summary><see cref="SelfCommand"/> for this process.</summary>
    public static IReadOnlyList<string> CurrentCommand()
        => SelfCommand(Environment.ProcessPath ?? throw new InvalidOperationException("The photo and file manager's executable is unknown."), typeof(MemoriesLaunch).Assembly.Location);

    /// <summary>How to start <paramref name="command"/> on the memories.</summary>
    /// <param name="command">The photo and file manager's command, from <see cref="SelfCommand"/>.</param>
    public static ProcessStartInfo StartInfo(IReadOnlyList<string> command)
    {
        var start = new ProcessStartInfo(command[0]) { UseShellExecute = false };
        foreach (var word in command.Skip(1)) start.ArgumentList.Add(word);
        start.ArgumentList.Add(ShowOption);
        start.ArgumentList.Add(MemoriesValue);

        return start;
    }

    /// <summary>Starts this executable on the memories and does not wait for it.</summary>
    /// <returns><see cref="Unit"/>; or why it could not start.</returns>
    public static Result<Unit, string> Start()
        => Try.Run(() =>
        {
            using var process = Process.Start(StartInfo(CurrentCommand()));

            return Unit.Instance;
        }).ToResult(exception => exception.Message);
}
