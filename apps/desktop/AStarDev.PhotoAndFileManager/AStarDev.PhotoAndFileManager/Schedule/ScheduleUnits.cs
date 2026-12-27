using System.Globalization;
using System.Text;

namespace AStarDev.PhotoAndFileManager.Schedule;

/// <summary>The jobs that run on a systemd user timer while the photo and file manager is closed.</summary>
internal enum ScheduledJob
{
    /// <summary><c>wallpaper next</c>: changes the wallpaper once its interval has passed.</summary>
    Wallpaper,

    /// <summary><c>memories notify</c>: notifies the day's memories at the chosen time.</summary>
    Memories
}

/// <summary>
/// Builds the systemd user units that run the photo and file manager's headless verbs: a <c>Type=exec</c> service per job and a timer with <c>Persistent=true</c>, so a run missed while the laptop slept happens once on waking.
/// The timers are wanted by <c>timers.target</c>, not <c>graphical-session.target</c>, because Cinnamon never starts that target; instead a verb exits <see cref="ScheduledRun.SessionNotReady"/>
/// until the session has shared its display and D-Bus with systemd, and <c>RestartForceExitStatus</c> retries it a minute later.
/// </summary>
internal static class ScheduleUnits
{
    private const string Prefix = "astardev-photomanager-";

    private const string Retry = """
        # Exit code 75: the desktop session has not shared its display and D-Bus yet, such as just after login, so try again in a minute.
        RestartForceExitStatus=75
        RestartSec=1min

        """;

    /// <summary>The service's file name, such as <c>astardev-photomanager-wallpaper.service</c>.</summary>
    /// <param name="job">The job.</param>
    public static string ServiceName(ScheduledJob job) => $"{Prefix}{Verb(job)[0]}.service";

    /// <summary>The timer's file name, such as <c>astardev-photomanager-wallpaper.timer</c>; it starts the service of the same name.</summary>
    /// <param name="job">The job.</param>
    public static string TimerName(ScheduledJob job) => $"{Prefix}{Verb(job)[0]}.timer";

    /// <summary>The command-line verb that runs <paramref name="job"/> headless.</summary>
    /// <param name="job">The job.</param>
    public static IReadOnlyList<string> Verb(ScheduledJob job) => job == ScheduledJob.Wallpaper ? ["wallpaper", "next"] : ["memories", "notify"];

    /// <summary>The service that runs <paramref name="job"/>'s verb through <paramref name="program"/>.</summary>
    /// <param name="job">The job.</param>
    /// <param name="program">The photo and file manager's command: its executable, or <c>dotnet</c> and its assembly.</param>
    /// <param name="dotnetRoot">
    /// The <c>DOTNET_ROOT</c> the app was started with, passed on so its app host finds a .NET installed outside the system folders, which a user service would not see; none when unset.
    /// </param>
    public static string Service(ScheduledJob job, IReadOnlyList<string> program, string? dotnetRoot)
        => $"""
            [Unit]
            Description=AStarDev Photo and File Manager: {(job == ScheduledJob.Wallpaper ? "change the desktop wallpaper" : "notify the day's memories")}

            [Service]
            Type=exec
            {(string.IsNullOrWhiteSpace(dotnetRoot) ? string.Empty : $"Environment={Quoted($"DOTNET_ROOT={dotnetRoot}")}\n")}ExecStart={ExecStart([.. program, .. Verb(job)])}
            {Retry}{(job == ScheduledJob.Memories ? "# A click on the notification starts the photo and file manager, which must outlive this run.\nKillMode=process\n" : string.Empty)}
            """.ReplaceLineEndings("\n");

    /// <summary>The wallpaper timer: it fires on <see cref="WallpaperCalendar"/> and the verb changes the wallpaper only once the interval has passed since the last change.</summary>
    /// <param name="intervalMinutes">Minutes between changes.</param>
    public static string WallpaperTimer(int intervalMinutes)
        => Timer($"change the desktop wallpaper every {intervalMinutes} minutes", $"{WallpaperCalendar(intervalMinutes)}\nAccuracySec=1s");

    /// <summary>
    /// When the wallpaper timer fires: every <c>gcd(interval, 60)</c> minutes on the clock, so every interval lands on a firing.
    /// A plain monotonic <c>OnUnitActiveSec</c> would follow the interval exactly but cannot catch up with <c>Persistent=true</c>.
    /// </summary>
    /// <param name="intervalMinutes">Minutes between changes.</param>
    public static string WallpaperCalendar(int intervalMinutes)
    {
        var step = (int)System.Numerics.BigInteger.GreatestCommonDivisor(intervalMinutes, 60);

        return step == 60 ? "*-*-* *:00:00" : $"*-*-* *:00/{step}:00";
    }

    /// <summary>The memories timer: daily at <paramref name="at"/>, local time.</summary>
    /// <param name="at">The time of day.</param>
    public static string MemoriesTimer(TimeOnly at)
    {
        var time = at.ToString("HH:mm", CultureInfo.InvariantCulture);

        return Timer($"notify the day's memories at {time}", $"*-*-* {time}:00");
    }

    /// <summary>
    /// <paramref name="words"/> as an <c>ExecStart=</c> value: each word in double quotes, so spaces stay in it, with <c>\</c> and <c>"</c> escaped,
    /// and <c>%</c> and <c>$</c> doubled so systemd expands no specifier or variable.
    /// </summary>
    /// <param name="words">The program and its arguments.</param>
    public static string ExecStart(IReadOnlyList<string> words) => string.Join(' ', words.Select(word => Quoted(word.Replace("$", "$$", StringComparison.Ordinal))));

    // A double-quoted systemd value: backslash, quote and newline escaped, and % doubled so no specifier is expanded.
    private static string Quoted(string value)
        => new StringBuilder(value).Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("%", "%%").Insert(0, '"').Append('"').ToString();

    private static string Timer(string description, string calendar)
        => $"""
            [Unit]
            Description=AStarDev Photo and File Manager: {description}

            [Timer]
            OnCalendar={calendar}
            Persistent=true

            [Install]
            WantedBy=timers.target

            """.ReplaceLineEndings("\n");
}
