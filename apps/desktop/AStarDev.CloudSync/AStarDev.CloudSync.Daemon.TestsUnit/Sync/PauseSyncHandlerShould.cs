using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AStarDev.CloudSync.Daemon.TestsUnit.Sync;

public sealed class PauseSyncHandlerShould : IDisposable
{
    private readonly string localRoot = Directory.CreateTempSubdirectory("cloudsync-pause-").FullName;
    private readonly RecordingIpcServer server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(localRoot, recursive: true);

    [Fact]
    public async Task claim_no_new_operation_after_a_pause()
    {
        await using var host = Host();
        var job = await NewJobAsync(host);
        await host.AddOperationAsync(job, OperationStatus.Pending, Token);

        var result = await PauseAsync(host);
        var processed = await host.Services.GetRequiredService<OperationScheduler>().RunOnceAsync(Token);

        result.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.Accepted);
        processed.ShouldBeOfType<Ok<bool, StoreError>>().Value.ShouldBeFalse();
        (await OperationsAsync(host)).Single().Status.ShouldBe(OperationStatus.Pending);
    }

    [Fact]
    public async Task let_a_running_operation_complete()
    {
        var executor = new GatedExecutor();
        await using var host = Host(services => services.RemoveAll<IOperationExecutor>().AddSingleton<IOperationExecutor>(executor));
        var job = await NewJobAsync(host);
        await host.AddOperationAsync(job, OperationStatus.Pending, Token);
        var running = host.Services.GetRequiredService<OperationScheduler>().RunOnceAsync(Token);
        await executor.Started.Task.WaitAsync(TimeSpan.FromSeconds(10), Token);

        var result = await PauseAsync(host);
        executor.Finish.SetResult();
        await running.WaitAsync(TimeSpan.FromSeconds(10), Token);

        result.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.Accepted);
        (await OperationsAsync(host)).Single().Status.ShouldBe(OperationStatus.Completed);
    }

    [Fact]
    public async Task start_no_crawl_after_a_pause()
    {
        await using var host = Host(provider: Provider());
        var job = await NewJobAsync(host);
        var scope = new SyncScope(job.Id, new RemoteItemId("docs"));
        await host.Services.GetRequiredService<ISyncScopeStore>().AddAsync(scope, Token);

        await PauseAsync(host);
        await host.Services.GetRequiredService<StartSyncHandler>().HandleAsync(new StartSync(job.Id.Value), Token);
        await Task.Delay(300, Token);

        (await CheckpointAsync(host, scope)).ShouldBe(CrawlCheckpoint.None);
    }

    [Fact]
    public async Task stop_a_crawl_that_is_running()
    {
        var provider = new StubCloudProvider { SnapshotResult = new Ok<ProviderSnapshotPage, ProviderError>(new ProviderSnapshotPage([StubCloudProvider.Item("a")], "next", null)) };
        await using var host = Host(provider: provider);
        var job = await NewJobAsync(host);
        var scope = new SyncScope(job.Id, new RemoteItemId("docs"));
        await host.Services.GetRequiredService<ISyncScopeStore>().AddAsync(scope, Token);
        await host.Services.GetRequiredService<StartSyncHandler>().HandleAsync(new StartSync(job.Id.Value), Token);

        await PauseAsync(host);
        var stopped = await CheckpointAsync(host, scope);
        await Task.Delay(300, Token);

        (await CheckpointAsync(host, scope)).ShouldBe(stopped);
    }

    [Fact]
    public async Task report_the_paused_state_and_announce_it_once_when_paused_twice()
    {
        await using var host = Host();
        await host.InitialiseDatabaseAsync(Token);

        await PauseAsync(host);
        var second = await PauseAsync(host);
        var status = await StatusAsync(host);

        second.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.Accepted);
        status.IsPaused.ShouldBeTrue();
        server.Published.OfType<SyncPaused>().Count().ShouldBe(1);
    }

    [Fact]
    public async Task save_the_pause_without_listing_it_as_a_setting()
    {
        await using var host = Host();
        await host.InitialiseDatabaseAsync(Token);

        await PauseAsync(host);
        var saved = await host.Services.GetRequiredService<ISyncPauseStore>().IsPausedAsync(Token);
        var settings = await host.Services.GetRequiredService<ISettingsStore>().GetAllAsync(Token);

        saved.ShouldBeOfType<Ok<bool, StoreError>>().Value.ShouldBeTrue();
        settings.ShouldBeOfType<Ok<IReadOnlyDictionary<string, string>, StoreError>>().Value.Keys.ShouldNotContain(key => key.Contains("pause", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task stay_paused_when_the_daemon_starts()
    {
        await using var host = Host(provider: Provider());
        var job = await NewJobAsync(host);
        var scope = new SyncScope(job.Id, new RemoteItemId("docs"));
        await host.Services.GetRequiredService<ISyncScopeStore>().AddAsync(scope, Token);
        await host.AddOperationAsync(job, OperationStatus.Pending, Token);
        await host.Services.GetRequiredService<ISyncPauseStore>().PauseAsync(Token);

        await host.StartAsync(Token);
        await Task.Delay(1500, Token);
        var status = await StatusAsync(host);
        var checkpoint = await CheckpointAsync(host, scope);
        var operations = await OperationsAsync(host);
        await host.StopAsync(Token);

        status.IsPaused.ShouldBeTrue();
        checkpoint.ShouldBe(CrawlCheckpoint.None);
        operations.Single(operation => operation.Type == OperationType.UploadFile).Status.ShouldBe(OperationStatus.Pending);
    }

    [Fact]
    public async Task reject_with_a_message_and_stay_running_when_the_pause_cannot_be_saved()
    {
        await using var host = Host(services => services.RemoveAll<ISyncPauseStore>().AddSingleton<ISyncPauseStore>(new FailingPauseStore()));
        await host.InitialiseDatabaseAsync(Token);

        var result = await PauseAsync(host);
        var status = await StatusAsync(host);

        var reply = result.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value;
        reply.Outcome.ShouldBe(CommandOutcome.Rejected);
        reply.Message.ShouldNotBeNullOrWhiteSpace();
        status.IsPaused.ShouldBeFalse();
        server.Published.OfType<SyncPaused>().ShouldBeEmpty();
    }

    [Fact]
    public async Task answer_the_command_and_publish_the_pause_over_ipc()
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        await using var client = UnixSocketIpc.CreateClient(host.SocketPath);
        var announced = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        client.OnEvent<SyncPaused>(_ => announced.TrySetResult());
        await host.StartAsync(Token);
        (await client.ConnectAsync(Token)).ShouldBeOfType<Ok<Unit, IpcError>>();
        (await client.SubscribeAsync(Token)).ShouldBeOfType<Ok<Unit, IpcError>>();

        var result = await client.SendAsync(new PauseSync(), Token);
        await announced.Task.WaitAsync(TimeSpan.FromSeconds(10), Token);
        var status = await client.QueryAsync(new GetSyncStatus(), Token);
        await host.StopAsync(Token);

        result.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.Accepted);
        status.ShouldBeOfType<Ok<SyncStatusView, IpcError>>().Value.IsPaused.ShouldBeTrue();
    }

    private static StubCloudProvider Provider() => new() { SnapshotResult = new Ok<ProviderSnapshotPage, ProviderError>(new ProviderSnapshotPage([StubCloudProvider.Item("a")], null, new DeltaToken("delta-1"))) };

    private DaemonTestHost Host(Action<IServiceCollection>? configure = null, ICloudProvider? provider = null)
        => DaemonTestHost.Create(configureServices: services =>
        {
            services.RemoveAll<ICloudProvider>().AddSingleton(provider ?? new StubCloudProvider());
            services.RemoveAll<IIpcServer>().AddSingleton<IIpcServer>(server);
            configure?.Invoke(services);
        });

    private static Task<Result<CommandResult, IpcError>> PauseAsync(DaemonTestHost host)
        => host.Services.GetRequiredService<PauseSyncHandler>().HandleAsync(new PauseSync(), Token);

    private static async Task<SyncStatusView> StatusAsync(DaemonTestHost host)
        => (await host.Services.GetRequiredService<SyncStatusQuery>().HandleAsync(new GetSyncStatus(), Token)).ShouldBeOfType<Ok<SyncStatusView, IpcError>>().Value;

    private async Task<SyncJob> NewJobAsync(DaemonTestHost host)
    {
        var account = await host.AddAccountAsync("id", AccountStatus.Connected, Token);

        return await host.AddJobAsync(account, localRoot, Token);
    }

    private static async Task<IReadOnlyList<Operation>> OperationsAsync(DaemonTestHost host)
        => (await host.Services.GetRequiredService<IOperationStore>().ListAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<Operation>, StoreError>>().Value;

    private static async Task<CrawlCheckpoint> CheckpointAsync(DaemonTestHost host, SyncScope scope)
        => (await host.Services.GetRequiredService<IItemIndexStore>().GetCheckpointAsync(scope, Token)).ShouldBeOfType<Ok<CrawlCheckpoint, StoreError>>().Value;

    private sealed class GatedExecutor : IOperationExecutor
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Finish { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<Result<Unit, ProviderError>> ExecuteAsync(Operation operation, CancellationToken cancellationToken)
        {
            Started.TrySetResult();
            await Finish.Task.WaitAsync(cancellationToken);

            return new Ok<Unit, ProviderError>(Unit.Instance);
        }
    }

    private sealed class FailingPauseStore : ISyncPauseStore
    {
        public Task<Result<bool, StoreError>> IsPausedAsync(CancellationToken cancellationToken) => Task.FromResult<Result<bool, StoreError>>(new Ok<bool, StoreError>(false));

        public Task<Result<Unit, StoreError>> PauseAsync(CancellationToken cancellationToken) => Task.FromResult<Result<Unit, StoreError>>(new Fail<Unit, StoreError>(new StorageFailed("disk full")));

        public Task<Result<Unit, StoreError>> ResumeAsync(CancellationToken cancellationToken) => Task.FromResult<Result<Unit, StoreError>>(new Fail<Unit, StoreError>(new StorageFailed("disk full")));
    }
}
