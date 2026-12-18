using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.UI.Startup;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.CloudSync.UI.TestsUnit.Startup;

/// <summary>Drives the start-at-login switch against a temp folder and a fake <c>systemctl</c>.</summary>
public sealed class LoginStartupViewModelShould : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), $"login-startup-vm-{Guid.NewGuid():N}");
    private readonly FakeSystemctl systemctl = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private LoginStartupPaths Paths => LoginStartupPaths.For(Path.Combine(root, "config"), Path.Combine(root, "data"), "/nonexistent-home");

    [Fact]
    public void start_off()
        => ViewModel().IsOn.ShouldBeFalse();

    [Fact]
    public async Task turn_on_and_stay_on_when_the_daemon_is_published()
    {
        PublishDaemon();
        var viewModel = ViewModel();

        await viewModel.ChangeAsync(true, Token);

        viewModel.IsOn.ShouldBeTrue();
        viewModel.Message.ShouldBeNull();
        ViewModel().IsOn.ShouldBeTrue();
    }

    [Fact]
    public async Task explain_the_publish_step_and_stay_off_when_the_daemon_is_not_published()
    {
        var viewModel = ViewModel();

        await viewModel.ChangeAsync(true, Token);

        viewModel.IsOn.ShouldBeFalse();
        viewModel.Message.ShouldNotBeNull().ShouldContain("dotnet publish");
        viewModel.Message.ShouldContain(Path.Combine(root, "data", "astardev-cloudsync"));
        systemctl.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task name_the_file_in_the_way_and_stay_off()
    {
        PublishDaemon();
        _ = Directory.CreateDirectory(Path.GetDirectoryName(Paths.AutostartEntry)!);
        File.WriteAllText(Paths.AutostartEntry, "[Desktop Entry]\n");
        var viewModel = ViewModel();

        await viewModel.ChangeAsync(true, Token);

        viewModel.IsOn.ShouldBeFalse();
        viewModel.Message.ShouldNotBeNull().ShouldContain(Paths.AutostartEntry);
    }

    [Fact]
    public async Task turn_off_again()
    {
        PublishDaemon();
        var viewModel = ViewModel();
        await viewModel.ChangeAsync(true, Token);

        await viewModel.ChangeAsync(false, Token);

        viewModel.IsOn.ShouldBeFalse();
        File.Exists(Paths.UnitFile).ShouldBeFalse();
    }

    [Fact]
    public async Task show_why_systemctl_failed()
    {
        PublishDaemon();
        systemctl.FailWith = "Failed to connect to bus";
        var viewModel = ViewModel();

        await viewModel.ChangeAsync(true, Token);

        viewModel.Message.ShouldNotBeNull().ShouldContain("Failed to connect to bus");
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, true);
    }

    private LoginStartupViewModel ViewModel() => new(new LoginStartupInstaller(systemctl, Paths, ["/opt/cs/AStarDev.CloudSync.UI"], NullLogger<LoginStartupInstaller>.Instance), EnglishTexts.Create());

    private void PublishDaemon()
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(Paths.Daemon)!);
        File.WriteAllText(Paths.Daemon, "assembly");
    }
}
