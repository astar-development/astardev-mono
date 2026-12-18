using AStarDev.CloudSync.UI.Startup;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.CloudSync.UI.TestsUnit.Startup;

/// <summary>Writes to a temp folder that stands in for <c>XDG_CONFIG_HOME</c> and <c>XDG_DATA_HOME</c>, and fakes <c>systemctl</c>, so no test touches the user's own units or autostart entries.</summary>
public sealed class LoginStartupInstallerShould : IDisposable
{
    private static readonly string[] Client = ["/opt/astardev/AStarDev.CloudSync.UI"];

    private readonly string root = Path.Combine(Path.GetTempPath(), $"login-startup-{Guid.NewGuid():N}");
    private readonly FakeSystemctl systemctl = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Config => Path.Combine(root, "config");

    private string Data => Path.Combine(root, "data with space");

    private string UnitFile => Path.Combine(Config, "systemd", "user", "astardev-cloudsync.service");

    private string AutostartEntry => Path.Combine(Config, "autostart", "astardev-cloudsync.desktop");

    private string Daemon => Path.Combine(Data, "astardev-cloudsync", "AStarDev.CloudSync.Daemon.dll");

    [Fact]
    public void find_the_files_under_the_xdg_folders()
    {
        var paths = LoginStartupPaths.For("/xdg/config", "/xdg/data", "/home/ada");

        (paths.UnitFile, paths.AutostartEntry, paths.Daemon).ShouldBe((
            "/xdg/config/systemd/user/astardev-cloudsync.service",
            "/xdg/config/autostart/astardev-cloudsync.desktop",
            "/xdg/data/astardev-cloudsync/AStarDev.CloudSync.Daemon.dll"));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(" ", "")]
    [InlineData("relative/config", "relative/data")]
    public void fall_back_to_the_home_folders_when_the_xdg_folders_are_unset_or_not_absolute(string? config, string? data)
    {
        var paths = LoginStartupPaths.For(config, data, "/home/ada");

        (paths.UnitFile, paths.AutostartEntry, paths.Daemon).ShouldBe((
            "/home/ada/.config/systemd/user/astardev-cloudsync.service",
            "/home/ada/.config/autostart/astardev-cloudsync.desktop",
            "/home/ada/.local/share/astardev-cloudsync/AStarDev.CloudSync.Daemon.dll"));
    }

    [Fact]
    public async Task write_the_unit_with_the_absolute_daemon_path_and_the_tray_autostart_entry_then_reload_systemd_and_enable_the_unit()
    {
        PublishDaemon();
        var installer = Installer();

        (await installer.TurnOnAsync(Token)).ShouldBeOfType<Ok<Unit, string>>();

        var unit = File.ReadAllText(UnitFile);
        unit.ShouldStartWith(LoginStartupFiles.Marker);
        unit.ShouldContain($"ExecStart=/usr/bin/env dotnet \"{Daemon}\"\n");
        unit.ShouldNotContain("%h");
        unit.ShouldContain("WantedBy=default.target");
        var entry = File.ReadAllText(AutostartEntry);
        entry.ShouldStartWith(LoginStartupFiles.Marker);
        entry.ShouldContain("[Desktop Entry]\nType=Application\n");
        entry.ShouldContain("Exec=\"/opt/astardev/AStarDev.CloudSync.UI\" \"--tray\"\n");
        systemctl.Runs.ShouldBe(["daemon-reload", "enable astardev-cloudsync.service"]);
        installer.IsOn.ShouldBeTrue();
    }

    [Fact]
    public async Task write_and_enable_nothing_when_the_daemon_is_not_published()
    {
        var installer = Installer();

        installer.IsDaemonPublished.ShouldBeFalse();
        (await installer.TurnOnAsync(Token)).ShouldBeOfType<Fail<Unit, string>>();

        File.Exists(UnitFile).ShouldBeFalse();
        File.Exists(AutostartEntry).ShouldBeFalse();
        systemctl.Runs.ShouldBeEmpty();
        installer.IsOn.ShouldBeFalse();
    }

    [Fact]
    public async Task leave_a_hand_installed_unit_alone_and_name_it_when_turning_on()
    {
        PublishDaemon();
        WriteForeign(UnitFile, "[Service]\nExecStart=/usr/bin/env dotnet %h/.local/share/astardev-cloudsync/AStarDev.CloudSync.Daemon.dll\n");
        var installer = Installer();

        installer.Blocker.ShouldBe(Option.Some(UnitFile));
        (await installer.TurnOnAsync(Token)).ShouldBeOfType<Fail<Unit, string>>();

        File.ReadAllText(UnitFile).ShouldStartWith("[Service]");
        File.Exists(AutostartEntry).ShouldBeFalse();
        systemctl.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task disable_and_delete_only_its_own_unit_and_entry_when_turning_off()
    {
        PublishDaemon();
        var installer = Installer();
        _ = await installer.TurnOnAsync(Token);
        var foreignEntry = Path.Combine(Config, "autostart", "someone-else.desktop");
        var foreignUnit = Path.Combine(Config, "systemd", "user", "someone-else.service");
        WriteForeign(foreignEntry, "[Desktop Entry]\nExec=someone-else\n");
        WriteForeign(foreignUnit, "[Service]\nExecStart=/usr/bin/someone-else\n");
        systemctl.Runs.Clear();

        (await installer.TurnOffAsync(Token)).ShouldBeOfType<Ok<Unit, string>>();

        systemctl.Runs.ShouldBe(["disable astardev-cloudsync.service", "daemon-reload"]);
        File.Exists(UnitFile).ShouldBeFalse();
        File.Exists(AutostartEntry).ShouldBeFalse();
        File.Exists(foreignEntry).ShouldBeTrue();
        File.Exists(foreignUnit).ShouldBeTrue();
        installer.IsOn.ShouldBeFalse();
    }

    [Fact]
    public async Task neither_disable_nor_delete_a_unit_or_entry_of_the_same_name_it_did_not_write_when_turning_off()
    {
        WriteForeign(UnitFile, "[Service]\nExecStart=/usr/bin/env dotnet /somewhere/AStarDev.CloudSync.Daemon.dll\n");
        WriteForeign(AutostartEntry, "[Desktop Entry]\nExec=cloudsync\n");

        (await Installer().TurnOffAsync(Token)).ShouldBeOfType<Ok<Unit, string>>();

        systemctl.Runs.ShouldBeEmpty();
        File.Exists(UnitFile).ShouldBeTrue();
        File.Exists(AutostartEntry).ShouldBeTrue();
    }

    [Fact]
    public async Task say_why_systemctl_failed()
    {
        PublishDaemon();
        systemctl.FailWith = "systemctl exited with code 1: Failed to connect to bus";

        (await Installer().TurnOnAsync(Token)).ShouldBeOfType<Fail<Unit, string>>().Error.ShouldBe("systemctl exited with code 1: Failed to connect to bus");
    }

    [Fact]
    public void quote_the_daemon_path_so_systemd_expands_no_specifier_or_variable()
        => LoginStartupFiles.Unit("/home/a%b/$x \"q\"/AStarDev.CloudSync.Daemon.dll")
            .ShouldContain("ExecStart=/usr/bin/env dotnet \"/home/a%%b/$$x \\\"q\\\"/AStarDev.CloudSync.Daemon.dll\"\n");

    [Fact]
    public void quote_the_autostart_command_as_the_desktop_entry_specification_asks()
        => LoginStartupFiles.AutostartEntry(["/opt/my apps/a%b$c\"d\\e", "--tray"])
            .ShouldContain("Exec=\"/opt/my apps/a%%b\\\\$c\\\\\"d\\\\\\\\e\" \"--tray\"\n");

    [Fact]
    public void start_the_client_through_dotnet_when_it_runs_as_an_assembly()
    {
        LoginStartupFiles.ClientCommand("/usr/lib64/dotnet/dotnet", "/opt/cs/AStarDev.CloudSync.UI.dll").ShouldBe(["/usr/lib64/dotnet/dotnet", "/opt/cs/AStarDev.CloudSync.UI.dll"]);
        LoginStartupFiles.ClientCommand("/opt/cs/AStarDev.CloudSync.UI", "/opt/cs/AStarDev.CloudSync.UI.dll").ShouldBe(["/opt/cs/AStarDev.CloudSync.UI"]);
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, true);
    }

    private LoginStartupInstaller Installer() => new(systemctl, LoginStartupPaths.For(Config, Data, "/nonexistent-home"), Client, NullLogger<LoginStartupInstaller>.Instance);

    private void PublishDaemon() => WriteForeign(Daemon, "assembly");

    private static void WriteForeign(string path, string content)
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }
}
