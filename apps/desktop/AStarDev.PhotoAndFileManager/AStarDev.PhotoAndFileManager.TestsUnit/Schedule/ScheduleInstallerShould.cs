using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Application;
using AStarDev.PhotoAndFileManager.Schedule;
using AStarDev.PhotoAndFileManager.TestsUnit.Wallpaper;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Schedule;

/// <summary>Writes units to a temp folder and fakes <c>systemctl</c>, so no test ever installs a timer on this machine.</summary>
public sealed class ScheduleInstallerShould : IDisposable
{
    private static readonly string[] Program = ["/opt/astardev/AStarDev.PhotoAndFileManager"];

    private readonly string folder = Path.Combine(Path.GetTempPath(), $"systemd-user-{Guid.NewGuid():N}");
    private readonly FakeProcessRunner runner = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void find_the_user_units_under_the_xdg_config_home_or_the_home_config_folder()
        => (ScheduleInstaller.DefaultFolder("/xdg/config", "/home/ada"), ScheduleInstaller.DefaultFolder(" ", "/home/ada"))
            .ShouldBe(("/xdg/config/systemd/user", "/home/ada/.config/systemd/user"));

    [Fact]
    public async Task write_the_units_then_reload_systemd_and_enable_and_start_the_timer()
    {
        var installer = Installer();

        (await installer.InstallAsync(ScheduledJob.Wallpaper, ScheduleUnits.WallpaperTimer(30), Token)).ShouldBeOfType<Ok<Unit, string>>();

        File.ReadAllText(Path.Combine(folder, "astardev-photomanager-wallpaper.service")).ShouldBe(ScheduleUnits.Service(ScheduledJob.Wallpaper, Program, null));
        File.ReadAllText(Path.Combine(folder, "astardev-photomanager-wallpaper.timer")).ShouldBe(ScheduleUnits.WallpaperTimer(30));
        Runs().ShouldBe(["systemctl --user daemon-reload", "systemctl --user enable --now astardev-photomanager-wallpaper.timer"]);
        installer.IsInstalled(ScheduledJob.Wallpaper).ShouldBeTrue();
        installer.IsInstalled(ScheduledJob.Memories).ShouldBeFalse();
    }

    [Fact]
    public async Task rewrite_the_timer_then_clear_its_start_limit_and_restart_it_when_the_schedule_changes()
    {
        var installer = Installer();
        _ = await installer.InstallAsync(ScheduledJob.Memories, ScheduleUnits.MemoriesTimer(new TimeOnly(9, 0)), Token);
        runner.Runs.Clear();

        (await installer.InstallAsync(ScheduledJob.Memories, ScheduleUnits.MemoriesTimer(new TimeOnly(7, 30)), Token)).ShouldBeOfType<Ok<Unit, string>>();

        File.ReadAllText(Path.Combine(folder, "astardev-photomanager-memories.timer")).ShouldContain("OnCalendar=*-*-* 07:30:00");
        Runs().ShouldBe(
        [
            "systemctl --user daemon-reload",
            "systemctl --user reset-failed astardev-photomanager-memories.timer",
            "systemctl --user restart astardev-photomanager-memories.timer",
        ]);
    }

    [Fact]
    public async Task run_nothing_when_the_units_are_already_as_asked()
    {
        var installer = Installer();
        _ = await installer.InstallAsync(ScheduledJob.Wallpaper, ScheduleUnits.WallpaperTimer(30), Token);
        runner.Runs.Clear();

        (await installer.InstallAsync(ScheduledJob.Wallpaper, ScheduleUnits.WallpaperTimer(30), Token)).ShouldBeOfType<Ok<Unit, string>>();

        runner.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task start_the_renamed_program_when_a_schedule_installed_under_the_old_name_is_saved_again()
    {
        var timer = ScheduleUnits.WallpaperTimer(30);
        _ = await Installer("/opt/astardev/old-name").InstallAsync(ScheduledJob.Wallpaper, timer, Token);
        runner.Runs.Clear();
        var renamed = MemoriesLaunch.SelfCommand("/usr/bin/dotnet", typeof(MemoriesLaunch).Assembly.Location);

        (await Installer([.. renamed]).UpdateAsync(ScheduledJob.Wallpaper, timer, Token)).ShouldBeOfType<Ok<Unit, string>>();

        var service = File.ReadAllText(Path.Combine(folder, "astardev-photomanager-wallpaper.service"));
        service.ShouldContain("/AStarDev.PhotoAndFileManager.dll\" \"wallpaper\" \"next\"");
        service.ShouldNotContain("old-name");
        Runs()[0].ShouldBe("systemctl --user daemon-reload");
    }

    [Fact]
    public async Task update_only_a_schedule_that_is_installed()
    {
        var installer = Installer();

        (await installer.UpdateAsync(ScheduledJob.Wallpaper, ScheduleUnits.WallpaperTimer(45), Token)).ShouldBeOfType<Ok<Unit, string>>();

        installer.IsInstalled(ScheduledJob.Wallpaper).ShouldBeFalse();
        runner.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task stop_and_disable_the_timer_then_delete_the_units_and_reload_systemd()
    {
        var installer = Installer();
        _ = await installer.InstallAsync(ScheduledJob.Wallpaper, ScheduleUnits.WallpaperTimer(30), Token);
        runner.Runs.Clear();

        (await installer.RemoveAsync(ScheduledJob.Wallpaper, Token)).ShouldBeOfType<Ok<Unit, string>>();

        Runs().ShouldBe(["systemctl --user disable --now astardev-photomanager-wallpaper.timer", "systemctl --user daemon-reload"]);
        Directory.EnumerateFiles(folder).ShouldBeEmpty();
        installer.IsInstalled(ScheduledJob.Wallpaper).ShouldBeFalse();
    }

    [Fact]
    public async Task say_why_systemctl_failed()
    {
        runner.FailWith = "systemctl exited with code 1: Failed to connect to bus";

        (await Installer().InstallAsync(ScheduledJob.Wallpaper, ScheduleUnits.WallpaperTimer(30), Token))
            .ShouldBeOfType<Fail<Unit, string>>().Error.ShouldBe("systemctl exited with code 1: Failed to connect to bus");
        runner.Runs.Count.ShouldBe(1);
    }

    public void Dispose()
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
    }

    private ScheduleInstaller Installer(params string[] program) => new(runner, folder, program is [] ? Program : program, null, NullLogger<ScheduleInstaller>.Instance);

    private List<string> Runs() => [.. runner.Runs.Select(run => $"{run.Program} {string.Join(' ', run.Arguments)}")];
}
