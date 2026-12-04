using System.ComponentModel;
using System.Diagnostics;
using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon;

/// <summary>
/// Moves files to the desktop trash with <c>gio trash</c>, which uses the trash of the drive that holds the file. Linux only.
/// The path is passed as one argument after <c>--</c>, never through a shell, so no file name can be read as an option or a command.
/// </summary>
/// <param name="executable">The tool to run: <see cref="Executable"/>, or a stand-in under test.</param>
internal sealed class GioFileTrash(string executable) : IFileTrash
{
    /// <summary>The name of the GLib tool that moves files to the trash.</summary>
    public const string Executable = "gio";

    /// <inheritdoc/>
    public DuplicateRemovalSupport Support => !OperatingSystem.IsLinux() ? DuplicateRemovalSupport.NotLinux
        : IsInstalled() ? DuplicateRemovalSupport.Available
        : DuplicateRemovalSupport.TrashToolMissing;

    /// <inheritdoc/>
    public async Task<Result<Unit, TrashFailed>> TrashAsync(string fullPath, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsLinux()) return new Fail<Unit, TrashFailed>(new TrashFailed("Moving files to the trash is supported on Linux only."));

        var start = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
        start.ArgumentList.Add("trash");
        start.ArgumentList.Add("--");
        start.ArgumentList.Add(fullPath);

        try
        {
            using var process = Process.Start(start) ?? throw new Win32Exception($"{executable} did not start.");
            var error = process.StandardError.ReadToEndAsync(cancellationToken);
            _ = process.StandardOutput.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            var reason = (await error.ConfigureAwait(false)).Trim();

            if (process.ExitCode != 0) return new Fail<Unit, TrashFailed>(new TrashFailed(reason.Length > 0 ? reason : $"{executable} exited with code {process.ExitCode}."));
            // Trust the disk, not the exit code: a file still in place was not trashed.
            if (File.Exists(fullPath)) return new Fail<Unit, TrashFailed>(new TrashFailed("The file is still in place after moving it to the trash."));

            return new Ok<Unit, TrashFailed>(Unit.Instance);
        }
        catch (Win32Exception exception)
        {
            return new Fail<Unit, TrashFailed>(new TrashFailed(exception.Message));
        }
    }

    private bool IsInstalled()
        => Path.IsPathRooted(executable)
            ? File.Exists(executable)
            : (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Any(folder => File.Exists(Path.Combine(folder, executable)));
}
