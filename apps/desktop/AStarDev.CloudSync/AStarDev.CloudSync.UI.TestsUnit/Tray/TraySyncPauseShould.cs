using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Home;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.CloudSync.Presentation.Notifications;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.UI.Navigation;
using AStarDev.CloudSync.UI.TestsUnit.Navigation;
using AStarDev.CloudSync.UI.TestsUnit.TestSupport;
using AStarDev.CloudSync.UI.Tray;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.UI.TestsUnit.Tray;

public sealed class TraySyncPauseShould
{
    private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(100);
    private static readonly CultureService Culture = new("en-GB");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private sealed class FakeShell : IMainWindowHost, IApplicationExit
    {
        public void Show()
        {
        }

        public void Hide()
        {
        }

        public void Exit()
        {
        }
    }

    private sealed class RecordingPresenter : INotificationPresenter
    {
        public List<Notification> Presented { get; } = [];

        public void Present(Notification notification) => Presented.Add(notification);
    }

    private sealed record Fixture(ConnectionViewModel Connection, TrayLifecycle Tray, TraySyncPause Pause, RecordingPresenter Presenter, StatusBarViewModel Bar);

    private static LocalisationService RealLocalisation()
    {
        var strings = LocalisationCatalogue.Load(typeof(LocalisationCatalogue).Assembly, "en-GB").ShouldBeOfType<Ok<IReadOnlyDictionary<string, string>, LocalisationError>>().Value;

        return new LocalisationService(Culture, new Dictionary<string, IReadOnlyDictionary<string, string>> { ["en-GB"] = strings }, "en-GB");
    }

    private static Fixture Create(FakeIpcClient client)
    {
        var shell = new FakeShell();
        var tray = new TrayLifecycle(shell, new NavigationService(Enum.GetValues<ScreenId>().Select(id => new FakeScreen(id))), shell);
        var connection = new ConnectionViewModel(() => client, Delay, Delay);
        var localisation = RealLocalisation();
        var presenter = new RecordingPresenter();
        var notifications = new NotificationService(presenter, target => tray.Open(target.Screen, target.TargetId), localisation, TimeProvider.System, TimeSpan.FromMinutes(5));

        return new Fixture(connection, tray, new TraySyncPause(connection, tray, () => client, notifications, localisation), presenter, new StatusBarViewModel(connection, localisation, Culture));
    }

    private static async Task WhileConnectedAsync(Fixture fixture, Func<Task> act)
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var run = fixture.Connection.RunAsync(source.Token);
        await WaitForAsync(() => fixture.Connection.State == ConnectionState.Connected);
        await act();
        await source.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(() => run);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition() && DateTime.UtcNow < deadline) await Task.Delay(5, Token);

        condition().ShouldBeTrue();
    }

    private static FakeIpcClient Client(bool paused) => new([], available: true) { SyncStatusReply = new Ok<SyncStatusView, IpcError>(new SyncStatusView(ProviderHealthState.Healthy, 0, 0, null, paused)) };

    [Fact]
    public void label_the_pause_item_in_spanish()
    {
        var strings = LocalisationCatalogue.Load(typeof(LocalisationCatalogue).Assembly, "es-ES").ShouldBeOfType<Ok<IReadOnlyDictionary<string, string>, LocalisationError>>().Value;

        strings["Tray.PauseSync"].ShouldBe("Pausar sincronización");
    }

    [Fact]
    public void enable_neither_item_while_the_state_is_unknown()
    {
        var fixture = Create(Client(false));

        fixture.Tray.CanPauseSync.ShouldBeFalse();
        fixture.Tray.CanResumeSync.ShouldBeFalse();
    }

    [Fact]
    public async Task enable_only_pause_while_syncing()
    {
        var fixture = Create(Client(false));

        await WhileConnectedAsync(fixture, () => WaitForAsync(() => fixture.Tray.CanPauseSync));

        fixture.Bar.SyncPausedText.ShouldBeEmpty();
    }

    [Fact]
    public async Task show_paused_and_enable_only_resume_when_the_daemon_reports_a_pause()
    {
        var fixture = Create(Client(true));

        await WhileConnectedAsync(fixture, async () =>
        {
            await WaitForAsync(() => fixture.Tray.CanResumeSync);
            fixture.Tray.CanPauseSync.ShouldBeFalse();
            fixture.Bar.SyncPausedText.ShouldBe("Sync: paused");
        });
    }

    [Fact]
    public async Task follow_the_paused_event_of_the_daemon()
    {
        var client = Client(false);
        var fixture = Create(client);

        await WhileConnectedAsync(fixture, async () =>
        {
            await WaitForAsync(() => fixture.Tray.CanPauseSync);
            client.Raise(new SyncPaused());
            fixture.Tray.CanPauseSync.ShouldBeFalse();
            fixture.Tray.CanResumeSync.ShouldBeTrue();
            fixture.Bar.SyncPausedText.ShouldBe("Sync: paused");
        });
    }

    [Fact]
    public async Task enable_neither_item_once_the_link_drops()
    {
        var fixture = Create(Client(false));

        await WhileConnectedAsync(fixture, async () =>
        {
            await WaitForAsync(() => fixture.Tray.CanPauseSync);
            fixture.Connection.State = ConnectionState.Disconnected;
            fixture.Tray.CanPauseSync.ShouldBeFalse();
            fixture.Tray.CanResumeSync.ShouldBeFalse();
        });
    }

    [Fact]
    public void label_the_resume_item_in_spanish()
    {
        var strings = LocalisationCatalogue.Load(typeof(LocalisationCatalogue).Assembly, "es-ES").ShouldBeOfType<Ok<IReadOnlyDictionary<string, string>, LocalisationError>>().Value;

        strings["Tray.ResumeSync"].ShouldBe("Reanudar sincronización");
    }

    [Fact]
    public async Task leave_the_paused_state_on_the_resumed_event_of_the_daemon()
    {
        var client = Client(true);
        var fixture = Create(client);

        await WhileConnectedAsync(fixture, async () =>
        {
            await WaitForAsync(() => fixture.Tray.CanResumeSync);
            client.Raise(new SyncResumed());
            fixture.Tray.CanPauseSync.ShouldBeTrue();
            fixture.Tray.CanResumeSync.ShouldBeFalse();
            fixture.Bar.SyncPausedText.ShouldBeEmpty();
        });
    }

    [Fact]
    public async Task send_resume_sync_from_the_tray_item()
    {
        var client = Client(true);
        var fixture = Create(client);

        fixture.Tray.ResumeSync();
        await WaitForAsync(() => client.Sent.Count > 0);

        client.Sent.ShouldBe([new ResumeSync()]);
        fixture.Presenter.Presented.ShouldBeEmpty();
    }

    [Fact]
    public async Task tell_the_user_each_time_the_daemon_declines_to_resume()
    {
        var client = Client(true);
        client.CommandReply = new Ok<CommandResult, IpcError>(new CommandResult(CommandOutcome.Rejected, "The resume could not be saved."));
        var fixture = Create(client);

        await fixture.Pause.ResumeAsync(Token);
        await fixture.Pause.ResumeAsync(Token);

        fixture.Presenter.Presented.Count.ShouldBe(2);
        fixture.Presenter.Presented[0].Message.ShouldBe("The resume could not be saved.");
        fixture.Presenter.Presented[0].Title.ShouldBe("Sync not resumed");
    }

    [Fact]
    public async Task tell_the_user_the_resume_was_only_partial_when_the_daemon_declines_but_is_no_longer_paused()
    {
        var client = Client(false);
        client.CommandReply = new Ok<CommandResult, IpcError>(new CommandResult(CommandOutcome.Rejected, "A sync job could not be read."));
        var fixture = Create(client);

        await fixture.Pause.ResumeAsync(Token);

        var notification = fixture.Presenter.Presented.ShouldHaveSingleItem();
        notification.Title.ShouldBe("Sync only partly resumed");
        notification.Message.ShouldBe("A sync job could not be read.");
    }

    [Theory]
    [InlineData("Title", "Sincronización reanudada solo en parte")]
    [InlineData("NextStep", "Reinicia el servicio en Configuración > Avanzado > Reiniciar daemon para iniciar los trabajos restantes.")]
    public void word_a_partial_resume_in_spanish(string part, string expected)
    {
        var strings = LocalisationCatalogue.Load(typeof(LocalisationCatalogue).Assembly, "es-ES").ShouldBeOfType<Ok<IReadOnlyDictionary<string, string>, LocalisationError>>().Value;

        strings[$"Notifications.SyncResumePartial.{part}"].ShouldBe(expected);
    }

    [Fact]
    public void point_the_partial_resume_next_step_at_the_restart_control_in_settings()
    {
        var strings = LocalisationCatalogue.Load(typeof(LocalisationCatalogue).Assembly, "en-GB").ShouldBeOfType<Ok<IReadOnlyDictionary<string, string>, LocalisationError>>().Value;

        strings["Notifications.SyncResumePartial.NextStep"].ShouldBe("Restart the daemon in Settings > Advanced > Restart daemon to start the remaining jobs.");
    }

    [Fact]
    public async Task tell_the_user_when_the_daemon_cannot_be_reached_to_resume()
    {
        var fixture = Create(new FakeIpcClient([], available: false));

        await fixture.Pause.ResumeAsync(Token);

        fixture.Presenter.Presented.Count.ShouldBe(1);
    }

    [Fact]
    public async Task send_pause_sync_from_the_tray_item()
    {
        var client = Client(false);
        var fixture = Create(client);

        fixture.Tray.PauseSync();
        await WaitForAsync(() => client.Sent.Count > 0);

        client.Sent.ShouldBe([new PauseSync()]);
        fixture.Presenter.Presented.ShouldBeEmpty();
    }

    [Fact]
    public async Task tell_the_user_each_time_the_daemon_declines()
    {
        var client = Client(false);
        client.CommandReply = new Ok<CommandResult, IpcError>(new CommandResult(CommandOutcome.Rejected, "The pause could not be saved."));
        var fixture = Create(client);

        await fixture.Pause.PauseAsync(Token);
        await fixture.Pause.PauseAsync(Token);

        fixture.Presenter.Presented.Count.ShouldBe(2);
        fixture.Presenter.Presented[0].Message.ShouldBe("The pause could not be saved.");
    }

    [Fact]
    public async Task tell_the_user_when_the_daemon_cannot_be_reached()
    {
        var fixture = Create(new FakeIpcClient([], available: false));

        await fixture.Pause.PauseAsync(Token);

        fixture.Presenter.Presented.Count.ShouldBe(1);
    }
}
