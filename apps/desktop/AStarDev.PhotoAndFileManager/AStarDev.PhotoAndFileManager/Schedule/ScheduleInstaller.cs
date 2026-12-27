using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Wallpaper;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.Schedule;

/// <summary>
/// Installs and removes the systemd user units of a <see cref="ScheduledJob"/>: writes them to <paramref name="folder"/>, then runs <c>systemctl --user</c> through <paramref name="runner"/>
/// with an argument list, never a shell. Tests pass a temp folder and a fake runner, so they never install a timer.
/// </summary>
/// <param name="runner">Runs <c>systemctl</c>.</param>
/// <param name="folder">The user unit folder, normally <see cref="DefaultFolder"/>.</param>
/// <param name="program">The photo and file manager's command the services run: its executable, or <c>dotnet</c> and its assembly.</param>
/// <param name="dotnetRoot">The <c>DOTNET_ROOT</c> the app was started with, passed on to the services; none when unset.</param>
/// <param name="logger">Logs installs, removals and failures.</param>
internal sealed class ScheduleInstaller(IProcessRunner runner, string folder, IReadOnlyList<string> program, string? dotnetRoot, ILogger<ScheduleInstaller> logger)
{
    private const string Systemctl = "systemctl";

    /// <summary><c>$XDG_CONFIG_HOME/systemd/user</c>, else <c>~/.config/systemd/user</c>: where systemd looks for a user's own units.</summary>
    /// <param name="xdgConfigHome">The <c>XDG_CONFIG_HOME</c> value. Null, empty or white space means unset.</param>
    /// <param name="homeDirectory">The user's home folder.</param>
    public static string DefaultFolder(string? xdgConfigHome, string homeDirectory)
        => Path.Combine(string.IsNullOrWhiteSpace(xdgConfigHome) ? Path.Combine(homeDirectory, ".config") : xdgConfigHome, "systemd", "user");

    /// <summary>Whether <paramref name="job"/>'s timer is installed.</summary>
    /// <param name="job">The job.</param>
    public bool IsInstalled(ScheduledJob job) => File.Exists(TimerPath(job));

    /// <summary>
    /// Writes <paramref name="job"/>'s service and <paramref name="timer"/>, reloads systemd, then enables and starts the timer, or clears its start limit and restarts it when it was installed already.
    /// Nothing is run when both files already hold the same units.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <param name="timer">The timer unit, from <see cref="ScheduleUnits"/>.</param>
    /// <returns><see cref="Unit"/>; or why the units could not be written or <c>systemctl</c> failed.</returns>
    public async Task<Result<Unit, string>> InstallAsync(ScheduledJob job, string timer, CancellationToken cancellationToken)
    {
        var service = ScheduleUnits.Service(job, program, dotnetRoot);
        var installed = IsInstalled(job);
        if (installed && Same(ServicePath(job), service) && Same(TimerPath(job), timer)) return Unit.Instance;

        var written = await Try.RunAsync(async token =>
        {
            _ = Directory.CreateDirectory(folder);
            await File.WriteAllTextAsync(ServicePath(job), service, token);
            await File.WriteAllTextAsync(TimerPath(job), timer, token);

            return Unit.Instance;
        }, cancellationToken).ToResultAsync(exception => exception.Message);
        var reloaded = await written.BindAsync(_ => RunAsync(["daemon-reload"], cancellationToken));
        var started = installed
            // Stepping the minutes box restarts the timer once a click; systemd refuses a sixth start in ten seconds ("start-limit-hit") until reset-failed.
            ? await reloaded.BindAsync(_ => RunAsync(["reset-failed", ScheduleUnits.TimerName(job)], cancellationToken))
                .BindAsync(_ => RunAsync(["restart", ScheduleUnits.TimerName(job)], cancellationToken))
            : await reloaded.BindAsync(_ => RunAsync(["enable", "--now", ScheduleUnits.TimerName(job)], cancellationToken));

        return Logged(started, job, () => ScheduleLog.Installed(logger, job));
    }

    /// <summary>Rewrites <paramref name="job"/>'s timer as <see cref="InstallAsync"/> does, only when it is installed, such as when its setting changes.</summary>
    /// <param name="job">The job.</param>
    /// <param name="timer">The timer unit, from <see cref="ScheduleUnits"/>.</param>
    /// <returns><see cref="Unit"/>; or why the units could not be written or <c>systemctl</c> failed.</returns>
    public Task<Result<Unit, string>> UpdateAsync(ScheduledJob job, string timer, CancellationToken cancellationToken)
        => IsInstalled(job) ? InstallAsync(job, timer, cancellationToken) : Task.FromResult(Result.Success<Unit, string>(Unit.Instance));

    /// <summary>Stops and disables <paramref name="job"/>'s timer, deletes its units and reloads systemd; the units are deleted even when <c>systemctl</c> fails.</summary>
    /// <param name="job">The job.</param>
    /// <returns><see cref="Unit"/>; or why <c>systemctl</c> failed or the units could not be deleted.</returns>
    public async Task<Result<Unit, string>> RemoveAsync(ScheduledJob job, CancellationToken cancellationToken)
    {
        var disabled = await RunAsync(["disable", "--now", ScheduleUnits.TimerName(job)], cancellationToken);
        var deleted = Try.Run(() =>
        {
            File.Delete(TimerPath(job));
            File.Delete(ServicePath(job));

            return Unit.Instance;
        }).ToResult(exception => exception.Message);
        var reloaded = await RunAsync(["daemon-reload"], cancellationToken);

        return Logged(disabled.Bind(_ => deleted).Bind(_ => reloaded), job, () => ScheduleLog.Removed(logger, job));
    }

    private static bool Same(string path, string content) => File.Exists(path) && File.ReadAllText(path) == content;

    private Task<Result<Unit, string>> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken) => runner.RunAsync(Systemctl, ["--user", .. arguments], cancellationToken);

    private Result<Unit, string> Logged(Result<Unit, string> result, ScheduledJob job, Action succeeded)
        => result.Tap(_ => succeeded(), reason => ScheduleLog.ChangeFailed(logger, job, reason));

    private string ServicePath(ScheduledJob job) => Path.Combine(folder, ScheduleUnits.ServiceName(job));

    private string TimerPath(ScheduledJob job) => Path.Combine(folder, ScheduleUnits.TimerName(job));
}
