using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.Schedule;
using AStarDev.PhotoAndFileManager.TestsUnit.Wallpaper;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Schedule;

/// <summary>Writes units to a temp folder and fakes <c>systemctl</c>, so no test ever installs a timer on this machine.</summary>
public sealed class ScheduleViewModelShould : IDisposable
{
    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);

    private readonly string folder = Path.Combine(Path.GetTempPath(), $"systemd-user-{Guid.NewGuid():N}");
    private readonly FakeProcessRunner runner = new();
    private int interval = 30;

    [Fact]
    public async Task install_the_schedule_and_show_it_is_installed()
    {
        var schedule = Schedule();
        var before = schedule.IsInstalled;

        await schedule.InstallCommand.ExecuteAsync(null);

        (before, schedule.IsInstalled, schedule.MessageText).ShouldBe((false, true, string.Empty));
        File.ReadAllText(Path.Combine(folder, "astardev-photomanager-wallpaper.timer")).ShouldBe(ScheduleUnits.WallpaperTimer(30));
    }

    [Fact]
    public async Task remove_the_schedule()
    {
        var schedule = Schedule();
        await schedule.InstallCommand.ExecuteAsync(null);

        await schedule.RemoveCommand.ExecuteAsync(null);

        schedule.IsInstalled.ShouldBeFalse();
        Directory.EnumerateFiles(folder).ShouldBeEmpty();
    }

    [Fact]
    public async Task rewrite_the_timer_when_the_setting_changes_while_installed()
    {
        var schedule = Schedule();
        await schedule.InstallCommand.ExecuteAsync(null);

        interval = 45;
        await schedule.UpdateAsync(TestContext.Current.CancellationToken);

        File.ReadAllText(Path.Combine(folder, "astardev-photomanager-wallpaper.timer")).ShouldBe(ScheduleUnits.WallpaperTimer(45));
    }

    [Fact]
    public async Task say_why_the_schedule_could_not_be_installed()
    {
        var schedule = Schedule();
        runner.FailWith = "systemctl exited with code 1: Failed to connect to bus";

        await schedule.InstallCommand.ExecuteAsync(null);

        schedule.MessageText.ShouldBe("The schedule could not be changed: systemctl exited with code 1: Failed to connect to bus");
    }

    public void Dispose()
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
    }

    private ScheduleViewModel Schedule()
        => new(new ScheduleInstaller(runner, folder, ["/opt/astardev/AStarDev.PhotoAndFileManager"], null, NullLogger<ScheduleInstaller>.Instance), ScheduledJob.Wallpaper, () => ScheduleUnits.WallpaperTimer(interval), English);
}
