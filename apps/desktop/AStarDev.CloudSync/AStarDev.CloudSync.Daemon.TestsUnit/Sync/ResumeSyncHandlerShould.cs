using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AStarDev.CloudSync.Daemon.TestsUnit.Sync;

public sealed class ResumeSyncHandlerShould : IDisposable
{
    private readonly string localRoot = Directory.CreateTempSubdirectory("cloudsync-resume-").FullName;
    private readonly RecordingIpcServer server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(localRoot, recursive: true);

    [Fact]
    public async Task run_queued_operations_after_a_resume()
    {
        await using var host = Host();
        var job = await NewJobAsync(host);
        await host.AddOperationAsync(job, OperationStatus.Pending, Token);
        await PauseAsync(host);

        var result = await ResumeAsync(host);
        var processed = await host.Services.GetRequiredService<OperationScheduler>().RunOnceAsync(Token);

        result.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.Accepted);
        processed.ShouldBeOfType<Ok<bool, StoreError>>().Value.ShouldBeTrue();
    }

    [Fact]
    public async Task continue_the_crawl_from_the_stored_checkpoint_without_a_start_sync()
    {
        var provider = new StubCloudProvider { SnapshotResult = new Ok<ProviderSnapshotPage, ProviderError>(new ProviderSnapshotPage([StubCloudProvider.Item("a")], "next", null)) };
        await using var host = Host(provider: provider);
        var job = await NewJobAsync(host);
        var scope = await AddScopeAsync(host, job);
        await host.Services.GetRequiredService<StartSyncHandler>().HandleAsync(new StartSync(job.Id.Value), Token);
        await WaitForAsync(async () => await CheckpointAsync(host, scope) != CrawlCheckpoint.None);
        await PauseAsync(host);
        provider.ResumeTokens.Clear();

        await ResumeAsync(host);
        await WaitForAsync(() => Task.FromResult(provider.ResumeTokens.Count > 0));
        await host.Services.GetRequiredService<SyncRunner>().PauseAsync(Token);

        provider.ResumeTokens[0].ShouldBe("next");
    }

    [Fact]
    public async Task crawl_only_enabled_jobs()
    {
        await using var host = Host(provider: Provider());
        var account = await host.AddAccountAsync("id", AccountStatus.Connected, Token);
        var disabled = await host.AddJobAsync(account, Directory.CreateDirectory(Path.Combine(localRoot, "off")).FullName, Token, enabled: false);
        var enabled = await host.AddJobAsync(await host.AddAccountAsync("other", AccountStatus.Connected, Token), Directory.CreateDirectory(Path.Combine(localRoot, "on")).FullName, Token);
        var disabledScope = await AddScopeAsync(host, disabled);
        var enabledScope = await AddScopeAsync(host, enabled);
        await PauseAsync(host);

        await ResumeAsync(host);
        await WaitForAsync(async () => await CheckpointAsync(host, enabledScope) != CrawlCheckpoint.None);
        await Task.Delay(300, Token);

        (await CheckpointAsync(host, disabledScope)).ShouldBe(CrawlCheckpoint.None);
    }

    [Fact]
    public async Task keep_a_job_held_for_another_reason_held()
    {
        await using var host = Host();
        var job = await NewJobAsync(host);
        await host.AddOperationAsync(job, OperationStatus.Pending, Token);
        var scheduler = host.Services.GetRequiredService<OperationScheduler>();
        await scheduler.PauseJobAsync(job.Id, Token);
        await PauseAsync(host);

        await ResumeAsync(host);
        var running = scheduler.RunOnceAsync(Token);
        await Task.Delay(300, Token);
        var heldBack = !running.IsCompleted;
        scheduler.ResumeJob(job.Id);
        await running.WaitAsync(TimeSpan.FromSeconds(10), Token);

        heldBack.ShouldBeTrue();
    }

    [Fact]
    public async Task stay_resumed_after_a_daemon_restart()
    {
        await using var first = Host();
        await first.InitialiseDatabaseAsync(Token);
        await PauseAsync(first);
        await ResumeAsync(first);

        await using var restarted = DaemonTestHost.Create(
            configureServices: services => services.RemoveAll<ICloudProvider>().AddSingleton<ICloudProvider>(new StubCloudProvider()),
            configuration: new Dictionary<string, string?> { [$"{DatabaseOptions.ConfigurationSection}:{nameof(DatabaseOptions.Path)}"] = first.DatabasePath });
        await restarted.StartAsync(Token);
        var status = await StatusAsync(restarted);
        await restarted.StopAsync(Token);

        status.IsPaused.ShouldBeFalse();
    }

    [Fact]
    public async Task report_the_running_state_and_announce_it_once_when_resumed_twice()
    {
        await using var host = Host();
        await host.InitialiseDatabaseAsync(Token);
        await PauseAsync(host);

        await ResumeAsync(host);
        var second = await ResumeAsync(host);
        var status = await StatusAsync(host);

        second.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.Accepted);
        status.IsPaused.ShouldBeFalse();
        server.Published.OfType<SyncResumed>().Count().ShouldBe(1);
    }

    [Fact]
    public async Task wait_for_a_pause_still_stopping_a_crawl_then_crawl_again()
    {
        var gate = new TaskCompletionSource();
        var provider = new StubCloudProvider { SnapshotGate = gate.Task, SnapshotResult = Provider().SnapshotResult };
        await using var host = Host(provider: provider);
        var job = await NewJobAsync(host);
        var scope = await AddScopeAsync(host, job);
        await host.Services.GetRequiredService<StartSyncHandler>().HandleAsync(new StartSync(job.Id.Value), Token);
        await WaitForAsync(() => Task.FromResult(provider.ResumeTokens.Count > 0));
        var pausing = PauseAsync(host);
        await WaitForAsync(() => Task.FromResult(host.Services.GetRequiredService<OperationScheduler>().IsPaused));

        var resuming = ResumeAsync(host);
        await Task.Delay(300, Token);
        var waited = !resuming.IsCompleted;
        gate.SetResult();
        await pausing.WaitAsync(TimeSpan.FromSeconds(10), Token);
        await resuming.WaitAsync(TimeSpan.FromSeconds(10), Token);

        waited.ShouldBeTrue();
        await WaitForAsync(async () => await CheckpointAsync(host, scope) != CrawlCheckpoint.None);
        server.Published.Where(published => published is SyncPaused or SyncResumed).Select(published => published.GetType()).ShouldBe([typeof(SyncPaused), typeof(SyncResumed)]);
    }

    [Fact]
    public async Task reject_with_a_message_and_stay_paused_when_the_pause_cannot_be_cleared()
    {
        await using var host = Host(services => services.RemoveAll<ISyncPauseStore>().AddSingleton<ISyncPauseStore>(new UnclearablePauseStore()));
        await host.InitialiseDatabaseAsync(Token);
        await PauseAsync(host);

        var result = await ResumeAsync(host);
        var status = await StatusAsync(host);

        var reply = result.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value;
        reply.Outcome.ShouldBe(CommandOutcome.Rejected);
        reply.Message.ShouldNotBeNullOrWhiteSpace();
        status.IsPaused.ShouldBeTrue();
        server.Published.OfType<SyncResumed>().ShouldBeEmpty();
    }

    [Fact]
    public async Task reject_with_a_message_but_stay_resumed_when_a_job_cannot_be_started()
    {
        var store = new UnreadableJobStore();
        await using var host = Host(services => services.RemoveAll<ISyncJobStore>().AddSingleton<ISyncJobStore>(store));
        await host.InitialiseDatabaseAsync(Token);
        store.Jobs = [new SyncJob(new SyncJobId(Guid.NewGuid()), new AccountId(Guid.NewGuid()), "OneDrive", localRoot, new RemoteItemId("root"), BootstrapMode.Merge, true, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch)];
        await PauseAsync(host);

        var result = await ResumeAsync(host);
        var status = await StatusAsync(host);

        var reply = result.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value;
        reply.Outcome.ShouldBe(CommandOutcome.Rejected);
        reply.Message.ShouldNotBeNullOrWhiteSpace();
        status.IsPaused.ShouldBeFalse();
        server.Published.OfType<SyncResumed>().Count().ShouldBe(1);
    }

    [Fact]
    public async Task answer_the_command_and_publish_the_resume_over_ipc()
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        await using var client = UnixSocketIpc.CreateClient(host.SocketPath);
        var announced = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        client.OnEvent<SyncResumed>(_ => announced.TrySetResult());
        await host.StartAsync(Token);
        (await client.ConnectAsync(Token)).ShouldBeOfType<Ok<Unit, IpcError>>();
        (await client.SubscribeAsync(Token)).ShouldBeOfType<Ok<Unit, IpcError>>();
        await client.SendAsync(new PauseSync(), Token);

        var result = await client.SendAsync(new ResumeSync(), Token);
        await announced.Task.WaitAsync(TimeSpan.FromSeconds(10), Token);
        var status = await client.QueryAsync(new GetSyncStatus(), Token);
        await host.StopAsync(Token);

        result.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.Accepted);
        status.ShouldBeOfType<Ok<SyncStatusView, IpcError>>().Value.IsPaused.ShouldBeFalse();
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

    private static Task<Result<CommandResult, IpcError>> ResumeAsync(DaemonTestHost host)
        => host.Services.GetRequiredService<ResumeSyncHandler>().HandleAsync(new ResumeSync(), Token);

    private static async Task<SyncStatusView> StatusAsync(DaemonTestHost host)
        => (await host.Services.GetRequiredService<SyncStatusQuery>().HandleAsync(new GetSyncStatus(), Token)).ShouldBeOfType<Ok<SyncStatusView, IpcError>>().Value;

    private async Task<SyncJob> NewJobAsync(DaemonTestHost host)
    {
        var account = await host.AddAccountAsync("id", AccountStatus.Connected, Token);

        return await host.AddJobAsync(account, localRoot, Token);
    }

    private static async Task<SyncScope> AddScopeAsync(DaemonTestHost host, SyncJob job)
    {
        var scope = new SyncScope(job.Id, new RemoteItemId("docs"));
        await host.Services.GetRequiredService<ISyncScopeStore>().AddAsync(scope, Token);

        return scope;
    }

    private static async Task<CrawlCheckpoint> CheckpointAsync(DaemonTestHost host, SyncScope scope)
        => (await host.Services.GetRequiredService<IItemIndexStore>().GetCheckpointAsync(scope, Token)).ShouldBeOfType<Ok<CrawlCheckpoint, StoreError>>().Value;

    private static async Task WaitForAsync(Func<Task<bool>> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!await condition() && DateTime.UtcNow < deadline) await Task.Delay(20, Token);

        (await condition()).ShouldBeTrue();
    }

    private sealed class UnreadableJobStore : ISyncJobStore
    {
        public IReadOnlyList<SyncJob> Jobs { get; set; } = [];

        public Task<Result<Unit, StoreError>> AddAsync(SyncJob job, CancellationToken cancellationToken) => Task.FromResult<Result<Unit, StoreError>>(new Ok<Unit, StoreError>(Unit.Instance));

        public Task<Result<SyncJob, StoreError>> GetAsync(SyncJobId id, CancellationToken cancellationToken) => Task.FromResult<Result<SyncJob, StoreError>>(new Fail<SyncJob, StoreError>(new StorageFailed("disk full")));

        public Task<Result<IReadOnlyList<SyncJob>, StoreError>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<Result<IReadOnlyList<SyncJob>, StoreError>>(new Ok<IReadOnlyList<SyncJob>, StoreError>(Jobs));
    }

    private sealed class UnclearablePauseStore : ISyncPauseStore
    {
        public Task<Result<bool, StoreError>> IsPausedAsync(CancellationToken cancellationToken) => Task.FromResult<Result<bool, StoreError>>(new Ok<bool, StoreError>(false));

        public Task<Result<Unit, StoreError>> PauseAsync(CancellationToken cancellationToken) => Task.FromResult<Result<Unit, StoreError>>(new Ok<Unit, StoreError>(Unit.Instance));

        public Task<Result<Unit, StoreError>> ResumeAsync(CancellationToken cancellationToken) => Task.FromResult<Result<Unit, StoreError>>(new Fail<Unit, StoreError>(new StorageFailed("disk full")));
    }
}
