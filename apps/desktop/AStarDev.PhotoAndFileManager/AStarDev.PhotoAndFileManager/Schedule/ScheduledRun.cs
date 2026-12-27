using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Application;
using AStarDev.PhotoAndFileManager.Memories;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Wallpaper;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.Schedule;

/// <summary>
/// The headless verbs a systemd timer runs, <c>wallpaper next</c> and <c>memories notify</c>: no window opens, the work is done once and the exit code says how it went.
/// Both read the same settings as the app, so with the app open as well the wallpaper still changes once per interval and the memories are notified once a day.
/// </summary>
internal static class ScheduledRun
{
    /// <summary>The work was done, or there was nothing to do.</summary>
    public const int Done = 0;

    /// <summary>The work failed; the reason is logged.</summary>
    public const int Failed = 1;

    /// <summary>The desktop session has not shared its environment with systemd yet; the service's <c>RestartForceExitStatus=75</c> retries. <c>EX_TEMPFAIL</c>.</summary>
    public const int SessionNotReady = 75;

    /// <summary>The job <paramref name="args"/> ask to run headless: exactly <c>wallpaper next</c> or <c>memories notify</c>.</summary>
    /// <param name="args">The command-line arguments.</param>
    /// <returns>The job; none to start the app.</returns>
    public static Option<ScheduledJob> Parse(IReadOnlyList<string> args)
        => args.SequenceEqual(ScheduleUnits.Verb(ScheduledJob.Wallpaper)) ? Option.Some(ScheduledJob.Wallpaper)
            : args.SequenceEqual(ScheduleUnits.Verb(ScheduledJob.Memories)) ? Option.Some(ScheduledJob.Memories)
            : Option.None<ScheduledJob>();

    /// <summary>
    /// Whether the desktop session has shared <c>XDG_CURRENT_DESKTOP</c>, a display (<c>WAYLAND_DISPLAY</c> or <c>DISPLAY</c>) and <c>DBUS_SESSION_BUS_ADDRESS</c>, which <c>gsettings</c> and <c>notify-send</c> need.
    /// A timer that catches up at login fires before GNOME or Cinnamon has imported them into systemd.
    /// </summary>
    /// <param name="environment">Reads an environment variable.</param>
    public static bool SessionReady(Func<string, string?> environment)
    {
        bool Set(string name) => !string.IsNullOrWhiteSpace(environment(name));

        return Set("XDG_CURRENT_DESKTOP") && (Set("WAYLAND_DISPLAY") || Set("DISPLAY")) && Set("DBUS_SESSION_BUS_ADDRESS");
    }

    /// <summary>Runs <paramref name="job"/> with the photo and file manager's services, once the desktop session is ready.</summary>
    /// <param name="job">The job.</param>
    /// <param name="environment">Reads an environment variable.</param>
    /// <param name="services">The photo and file manager's services; the host is never started, so no background work runs.</param>
    /// <returns>The exit code: <see cref="Done"/>, <see cref="Failed"/> or <see cref="SessionNotReady"/>.</returns>
    public static async Task<int> RunAsync(ScheduledJob job, Func<string, string?> environment, IServiceProvider services, CancellationToken cancellationToken)
    {
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(ScheduledRun).FullName!);
        if (!SessionReady(environment))
        {
            ScheduleLog.SessionNotReady(logger, job);

            return SessionNotReady;
        }

        return job == ScheduledJob.Wallpaper
            ? await WallpaperAsync(services.GetRequiredService<WallpaperChanger>(), logger, cancellationToken)
            : await MemoriesAsync(services.GetRequiredService<MemoriesNotifier>(), MemoriesLaunch.Start, logger, cancellationToken);
    }

    /// <summary>Changes the wallpaper when the rotation is on and its interval has passed since the last change, by this run, another or the app.</summary>
    /// <param name="changer">Changes the wallpaper.</param>
    /// <param name="logger">Logs the outcome.</param>
    /// <returns><see cref="Done"/> when changed, not due, or no photo fits; else <see cref="Failed"/>.</returns>
    public static async Task<int> WallpaperAsync(WallpaperChanger changer, ILogger logger, CancellationToken cancellationToken)
        => (await changer.NextIfDueAsync(cancellationToken)).Match(
            changed => Finished(logger, ScheduledJob.Wallpaper, changed is Option<IReadOnlyList<Photo>>.Some ? "changed" : "not due"),
            error => error.Problem == WallpaperProblem.NoPhoto
                ? Finished(logger, ScheduledJob.Wallpaper, "no photo fits")
                : Fail(logger, ScheduledJob.Wallpaper, $"{error.Problem}: {error.Detail}"));

    /// <summary>Shows the day's memories notification when it is due, and opens the photo and file manager on the memories when it is clicked.</summary>
    /// <param name="notifier">Notifies the day's memories.</param>
    /// <param name="openMemories">Starts the photo and file manager on the memories.</param>
    /// <param name="logger">Logs the outcome.</param>
    /// <returns><see cref="Done"/>; or <see cref="Failed"/> when the notification could not be shown or the photo and file manager not started.</returns>
    public static async Task<int> MemoriesAsync(MemoriesNotifier notifier, Func<Result<Unit, string>> openMemories, ILogger logger, CancellationToken cancellationToken)
        => (await notifier.NotifyAsync(cancellationToken))
            .Bind(outcome => outcome == MemoriesNotificationOutcome.Clicked ? openMemories().Map(_ => outcome) : Result.Success<MemoriesNotificationOutcome, string>(outcome))
            .Match(outcome => Finished(logger, ScheduledJob.Memories, outcome.ToString()), reason => Fail(logger, ScheduledJob.Memories, reason));

    private static int Finished(ILogger logger, ScheduledJob job, string outcome)
    {
        ScheduleLog.Ran(logger, job, outcome);

        return Done;
    }

    private static int Fail(ILogger logger, ScheduledJob job, string reason)
    {
        ScheduleLog.RunFailed(logger, job, reason);

        return Failed;
    }
}
