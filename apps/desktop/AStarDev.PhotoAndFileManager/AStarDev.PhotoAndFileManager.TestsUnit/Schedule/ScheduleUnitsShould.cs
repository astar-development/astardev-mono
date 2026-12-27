using AStarDev.PhotoAndFileManager.Schedule;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Schedule;

public sealed class ScheduleUnitsShould
{
    private static readonly string[] Program = ["/opt/astardev/AStarDev.PhotoAndFileManager"];

    [Fact]
    public void run_the_wallpaper_verb_with_a_retry_while_the_desktop_session_is_not_ready()
        => ScheduleUnits.Service(ScheduledJob.Wallpaper, Program, null).ShouldBe(
            """
            [Unit]
            Description=AStarDev Photo and File Manager: change the desktop wallpaper

            [Service]
            Type=exec
            ExecStart="/opt/astardev/AStarDev.PhotoAndFileManager" "wallpaper" "next"
            # Exit code 75: the desktop session has not shared its display and D-Bus yet, such as just after login, so try again in a minute.
            RestartForceExitStatus=75
            RestartSec=1min

            """.ReplaceLineEndings("\n"));

    [Fact]
    public void run_the_memories_verb_and_leave_the_photo_manager_open_after_a_click()
        => ScheduleUnits.Service(ScheduledJob.Memories, Program, null).ShouldBe(
            """
            [Unit]
            Description=AStarDev Photo and File Manager: notify the day's memories

            [Service]
            Type=exec
            ExecStart="/opt/astardev/AStarDev.PhotoAndFileManager" "memories" "notify"
            # Exit code 75: the desktop session has not shared its display and D-Bus yet, such as just after login, so try again in a minute.
            RestartForceExitStatus=75
            RestartSec=1min
            # A click on the notification starts the photo and file manager, which must outlive this run.
            KillMode=process

            """.ReplaceLineEndings("\n"));

    [Fact]
    public void pass_on_the_dotnet_root_the_app_host_was_started_with()
        => ScheduleUnits.Service(ScheduledJob.Wallpaper, Program, "/home/ada/.dotnet 100%").ShouldContain(
            "Type=exec\nEnvironment=\"DOTNET_ROOT=/home/ada/.dotnet 100%%\"\nExecStart=\"/opt/astardev/AStarDev.PhotoAndFileManager\" \"wallpaper\" \"next\"\n");

    [Fact]
    public void check_the_wallpaper_on_the_interval_and_catch_up_once_after_sleep()
        => ScheduleUnits.WallpaperTimer(30).ShouldBe(
            """
            [Unit]
            Description=AStarDev Photo and File Manager: change the desktop wallpaper every 30 minutes

            [Timer]
            OnCalendar=*-*-* *:00/30:00
            AccuracySec=1s
            Persistent=true

            [Install]
            WantedBy=timers.target

            """.ReplaceLineEndings("\n"));

    [Theory]
    [InlineData(1, "*-*-* *:00/1:00")]
    [InlineData(5, "*-*-* *:00/5:00")]
    [InlineData(45, "*-*-* *:00/15:00")]
    [InlineData(60, "*-*-* *:00:00")]
    [InlineData(90, "*-*-* *:00/30:00")]
    [InlineData(1440, "*-*-* *:00:00")]
    public void check_as_often_as_the_interval_needs_on_a_clock_aligned_grid(int minutes, string calendar)
        => ScheduleUnits.WallpaperCalendar(minutes).ShouldBe(calendar);

    [Fact]
    public void notify_the_memories_daily_at_the_chosen_time_and_catch_up_once_after_sleep()
        => ScheduleUnits.MemoriesTimer(new TimeOnly(7, 5)).ShouldBe(
            """
            [Unit]
            Description=AStarDev Photo and File Manager: notify the day's memories at 07:05

            [Timer]
            OnCalendar=*-*-* 07:05:00
            Persistent=true

            [Install]
            WantedBy=timers.target

            """.ReplaceLineEndings("\n"));

    [Theory]
    [InlineData("/home/ada/My Apps/AStarDev.PhotoAndFileManager", "\"/home/ada/My Apps/AStarDev.PhotoAndFileManager\"")]
    [InlineData("/opt/a\"b\\c", "\"/opt/a\\\"b\\\\c\"")]
    [InlineData("/opt/100%/$HOME", "\"/opt/100%%/$$HOME\"")]
    public void quote_each_word_of_the_command_for_systemd(string program, string execStart)
        => ScheduleUnits.ExecStart([program]).ShouldBe(execStart);

    [Fact]
    public void name_the_units_after_the_photo_manager_and_the_job()
        => (ScheduleUnits.TimerName(ScheduledJob.Wallpaper), ScheduleUnits.ServiceName(ScheduledJob.Memories))
            .ShouldBe(("astardev-photomanager-wallpaper.timer", "astardev-photomanager-memories.service"));
}
