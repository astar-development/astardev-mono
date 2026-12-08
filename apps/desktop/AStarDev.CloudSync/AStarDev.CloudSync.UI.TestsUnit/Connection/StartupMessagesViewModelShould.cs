using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.UI.Composition;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AStarDev.CloudSync.UI.TestsUnit.Connection;

public sealed class StartupMessagesViewModelShould
{
    private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(100);

    private static ILocalisationService Localisation()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddCloudSyncUi();

        return builder.Build().Services.GetRequiredService<ILocalisationService>();
    }

    private static DaemonStatusView Starting(StartupStep step, string? detail = null) => new(DaemonState.Starting, "1.0.0", DateTimeOffset.UnixEpoch, step, detail);

    private static (ConnectionViewModel Connection, StartupMessagesViewModel Messages, ManualTimerProvider Time) Create()
    {
        var connection = new ConnectionViewModel(() => new FakeIpcClient([], available: false), Delay, Delay);
        var time = new ManualTimerProvider();

        return (connection, new StartupMessagesViewModel(connection, Localisation(), time), time);
    }

    [Fact]
    public void wait_for_the_daemon_until_it_reports_a_step()
    {
        var (_, messages, _) = Create();

        messages.Message.ShouldBe("Waiting for the CloudSync daemon...");
        messages.IsHolding.ShouldBeFalse();
    }

    [Fact]
    public void hold_each_step_until_its_minimum_display_has_passed()
    {
        var (connection, messages, time) = Create();

        connection.DaemonStatus = Starting(StartupStep.LoadingAccounts);
        connection.DaemonStatus = Starting(StartupStep.SigningIn, "me@example.com");
        var held = messages.Message;
        time.FireDue();
        var next = messages.Message;
        time.FireDue();

        (held, next).ShouldBe(("Loading accounts...", "Signing in to me@example.com..."));
        messages.IsHolding.ShouldBeFalse();
    }

    [Fact]
    public void end_on_the_connected_message_and_stop_following_the_daemon()
    {
        var (connection, messages, time) = Create();

        connection.HasConnected = true;
        time.FireDue();
        connection.DaemonStatus = Starting(StartupStep.LoadingAccounts);

        messages.Message.ShouldBe("Connected. Loading the dashboard...");
        messages.IsHolding.ShouldBeFalse();
    }

    [Fact]
    public void have_text_for_every_startup_step()
    {
        var localisation = Localisation();

        foreach (var step in Enum.GetValues<StartupStep>().Where(step => step != StartupStep.Ready))
            localisation.Get(LocalisationKey.From($"Startup.Step.{step}")).ShouldNotStartWith("!");
    }
}
