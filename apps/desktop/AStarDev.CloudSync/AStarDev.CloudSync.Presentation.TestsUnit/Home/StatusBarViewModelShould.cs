using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Dashboard;
using AStarDev.CloudSync.Presentation.Home;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Presentation.TestsUnit.Home;

public sealed class StatusBarViewModelShould
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(100);
    private static readonly SyncStatusView Busy = new(ProviderHealthState.Degraded, 7, 2, new DateTimeOffset(2026, 11, 22, 9, 30, 0, TimeSpan.Zero));
    private static readonly CultureService Culture = new("en-GB", new UtcZoneTime());
    private static readonly string LastActivityTime = Culture.FormatMoment(Busy.LastActivityAt!.Value);
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static LocalisationService RealLocalisation()
    {
        var strings = LocalisationCatalogue.Load(typeof(LocalisationCatalogue).Assembly, "en-GB").ShouldBeOfType<Ok<IReadOnlyDictionary<string, string>, LocalisationError>>().Value;

        return new LocalisationService(Culture, new Dictionary<string, IReadOnlyDictionary<string, string>> { ["en-GB"] = strings }, "en-GB");
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (!condition() && DateTime.UtcNow < deadline) await Task.Delay(5, Token);

        condition().ShouldBeTrue();
    }

    [Fact]
    public async Task show_the_daemon_values()
    {
        var client = new FakeIpcClient([], available: true) { SyncStatusReply = new Ok<SyncStatusView, IpcError>(Busy) };
        var connection = new ConnectionViewModel(() => client, Delay, Delay);
        var bar = new StatusBarViewModel(connection, RealLocalisation(), Culture);
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var run = connection.RunAsync(source.Token);
        await WaitForAsync(() => bar.QueueActivityText.Contains('7'));
        await source.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(() => run);

        bar.ConnectionText.ShouldBe("Connected");
        bar.ProviderHealth.Level.ShouldBe(TrustLevel.Degraded);
        bar.ErrorStateText.ShouldContain("2");
        bar.LastActivityText.ShouldContain(LastActivityTime);
    }

    [Fact]
    public async Task follow_status_changes_pushed_by_the_daemon()
    {
        var client = new FakeIpcClient([], available: true) { SyncStatusReply = new Ok<SyncStatusView, IpcError>(Busy) };
        var connection = new ConnectionViewModel(() => client, Delay, Delay);
        var bar = new StatusBarViewModel(connection, RealLocalisation(), Culture);
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var run = connection.RunAsync(source.Token);
        await WaitForAsync(() => bar.QueueActivityText.Contains('7'));
        client.Raise(new SyncStatusChanged(new SyncStatusView(ProviderHealthState.Healthy, 0, 0, null)));
        await source.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(() => run);

        bar.ProviderHealth.Level.ShouldBe(TrustLevel.Healthy);
        bar.QueueActivityText.ShouldNotContain('7');
    }

    [Fact]
    public async Task show_disconnected_when_the_daemon_link_is_down()
    {
        var first = new FakeIpcClient([], available: true) { SyncStatusReply = new Ok<SyncStatusView, IpcError>(Busy) };
        var queue = new Queue<FakeIpcClient>([first, new FakeIpcClient([], available: false)]);
        var connection = new ConnectionViewModel(() => queue.Count > 1 ? queue.Dequeue() : queue.Peek(), Delay, Delay);
        var bar = new StatusBarViewModel(connection, RealLocalisation(), Culture);
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var run = connection.RunAsync(source.Token);
        await WaitForAsync(() => bar.QueueActivityText.Contains('7'));
        first.Drop();
        await WaitForAsync(() => connection.State == ConnectionState.Disconnected && bar.ConnectionText == "Disconnected");
        await source.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(() => run);

        bar.QueueActivityText.ShouldNotContain('7');
        bar.ErrorStateText.ShouldNotContain('2');
        bar.LastActivityText.ShouldNotContain(LastActivityTime);
        bar.ProviderHealth.Level.ShouldBe(TrustLevel.Unknown);
        (bar.ProviderHealth.Text, bar.QueueActivityText, bar.ErrorStateText, bar.LastActivityText).ShouldBe(("Provider health: Unknown", "Queue: unknown", "Errors: unknown", "Last activity: unknown"));
    }

    [Theory]
    [InlineData(1, "Errors: 1 needs a decision")]
    [InlineData(2, "Errors: 2 need a decision")]
    public async Task word_the_errors_for_their_count_and_say_when_nothing_has_happened_yet(int errors, string expected)
    {
        var client = new FakeIpcClient([], available: true) { SyncStatusReply = new Ok<SyncStatusView, IpcError>(new SyncStatusView(ProviderHealthState.Healthy, 7, errors, null)) };
        var connection = new ConnectionViewModel(() => client, Delay, Delay);
        var bar = new StatusBarViewModel(connection, RealLocalisation(), Culture);
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var run = connection.RunAsync(source.Token);
        await WaitForAsync(() => bar.QueueActivityText.Contains('7'));
        var shown = (bar.ErrorStateText, bar.LastActivityText);
        await source.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(() => run);

        shown.ShouldBe((expected, "Last activity: none yet"));
    }
}
