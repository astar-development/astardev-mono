using AStarDev.CloudSync.UI.Diagnostics;
using AStarDev.CloudSync.UI.Tray;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.UI.Startup;

/// <summary>
/// Starts CloudSync at login on KDE Plasma: writes and enables the daemon's systemd user unit and writes an XDG autostart entry that starts the client in the tray, and undoes both.
/// It never writes, enables, disables or deletes a file it did not write: only a file starting with <see cref="LoginStartupFiles.Marker"/> is its own.
/// <c>systemctl</c> runs through <paramref name="systemctl"/>, so tests pass a temp folder and a fake and never touch the user's own units.
/// </summary>
/// <param name="systemctl">Runs <c>systemctl --user</c>.</param>
/// <param name="paths">Where the unit, the entry and the published daemon are.</param>
/// <param name="client">The client's own command, from <see cref="LoginStartupFiles.ClientCommand"/>.</param>
/// <param name="logger">Logs changes and failures. No path is logged.</param>
internal sealed class LoginStartupInstaller(ISystemctl systemctl, LoginStartupPaths paths, IReadOnlyList<string> client, ILogger<LoginStartupInstaller> logger)
{
    /// <summary>The folder the daemon must be published to.</summary>
    public string DaemonFolder => paths.DaemonFolder;

    /// <summary>Whether CloudSync starts at login: both its unit and its autostart entry exist.</summary>
    public bool IsOn => LoginStartupFiles.IsOurs(paths.UnitFile) && LoginStartupFiles.IsOurs(paths.AutostartEntry);

    /// <summary>Whether the daemon is published where the unit runs it.</summary>
    public bool IsDaemonPublished => File.Exists(paths.Daemon);

    /// <summary>The first file CloudSync would write that already exists and is not its own; none when nothing is in the way.</summary>
    public Option<string> Blocker
        => new[] { paths.UnitFile, paths.AutostartEntry }.FirstOrDefault(path => File.Exists(path) && !LoginStartupFiles.IsOurs(path)) is { } path ? Option.Some(path) : Option.None<string>();

    /// <summary>Writes the unit and the autostart entry, reloads systemd and enables the unit; the running daemon is left alone and the unit starts at the next login.</summary>
    /// <param name="cancellationToken">Cancelling abandons the change part way.</param>
    /// <returns><see cref="Unit"/>; or why nothing was written (the daemon is not published, or a file is not CloudSync's), or why writing or <c>systemctl</c> failed.</returns>
    public async Task<Result<Unit, string>> TurnOnAsync(CancellationToken cancellationToken)
    {
        if (!IsDaemonPublished) return Result.Failure<Unit, string>("The daemon is not published.");
        if (Blocker is Option<string>.Some) return Result.Failure<Unit, string>("A unit or autostart entry CloudSync did not write is in the way.");

        var written = await Try.RunAsync(async token =>
        {
            await WriteAsync(paths.UnitFile, LoginStartupFiles.Unit(paths.Daemon), token);
            await WriteAsync(paths.AutostartEntry, LoginStartupFiles.AutostartEntry([.. client, TrayStart.Option]), token);

            return Unit.Instance;
        }, cancellationToken).ToResultAsync(exception => exception.Message);
        var enabled = await written.BindAsync(_ => systemctl.RunAsync(["daemon-reload"], cancellationToken))
            .BindAsync(_ => systemctl.RunAsync(["enable", LoginStartupFiles.UnitName], cancellationToken));

        return Logged(enabled, true);
    }

    /// <summary>Disables and deletes CloudSync's own unit, reloads systemd and deletes its own autostart entry; the files are deleted even when <c>systemctl</c> fails, and the running daemon is left alone.</summary>
    /// <param name="cancellationToken">Cancelling abandons the wait for <c>systemctl</c>.</param>
    /// <returns><see cref="Unit"/>; or why <c>systemctl</c> failed or a file could not be deleted.</returns>
    public async Task<Result<Unit, string>> TurnOffAsync(CancellationToken cancellationToken)
    {
        var ownUnit = LoginStartupFiles.IsOurs(paths.UnitFile);
        var disabled = ownUnit ? await systemctl.RunAsync(["disable", LoginStartupFiles.UnitName], cancellationToken) : Result.Success<Unit, string>(Unit.Instance);
        var deleted = Try.Run(() =>
        {
            if (ownUnit) File.Delete(paths.UnitFile);
            if (LoginStartupFiles.IsOurs(paths.AutostartEntry)) File.Delete(paths.AutostartEntry);

            return Unit.Instance;
        }).ToResult(exception => exception.Message);
        var reloaded = ownUnit ? await systemctl.RunAsync(["daemon-reload"], cancellationToken) : Result.Success<Unit, string>(Unit.Instance);

        return Logged(disabled.Bind(_ => deleted).Bind(_ => reloaded), false);
    }

    private static async Task WriteAsync(string path, string content, CancellationToken cancellationToken)
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, content, cancellationToken);
    }

    private Result<Unit, string> Logged(Result<Unit, string> result, bool on)
        => result.Tap(_ => UiLog.LoginStartupChanged(logger, on), reason => UiLog.LoginStartupFailed(logger, on, reason));
}
