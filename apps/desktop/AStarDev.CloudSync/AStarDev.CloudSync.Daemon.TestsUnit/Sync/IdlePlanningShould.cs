using System.Runtime.Versioning;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.Daemon.TestsUnit.Sync;

public sealed class IdlePlanningShould : IDisposable
{
    private const int JobPlannedEvent = 1200;
    private readonly string localRoot = Directory.CreateTempSubdirectory("cloudsync-idle-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(localRoot, recursive: true);

    [Fact]
    public async Task stop_planning_while_the_delta_applies_nothing_and_nothing_is_written()
    {
        await using var sync = await StartedAsync(Provider());
        await sync.CyclesAsync(4);
        var settled = sync.Plans;

        await sync.CyclesAsync(4);

        settled.ShouldBeInRange(1, 2);
        sync.Plans.ShouldBe(settled);
    }

    [Fact]
    public async Task stop_planning_while_an_open_conflict_waits_and_idle_workers_look_for_work()
    {
        await using var sync = await StartedAsync(Provider(), observeLocalA: true);
        var operations = sync.Host.Services.GetRequiredService<IOperationStore>();
        await sync.CyclesAsync(4);
        var settled = sync.Plans;

        for (var cycle = 0; cycle < 4; cycle++)
        {
            await operations.ClaimNextAsync(DateTimeOffset.UtcNow, 1, Token);
            await sync.CyclesAsync(1);
        }

        (await sync.Host.Services.GetRequiredService<IConflictStore>().CountOpenAsync(Token)).ShouldBeOfType<Ok<int, StoreError>>().Value.ShouldBe(1);
        sync.Plans.ShouldBe(settled);
    }

    [Fact]
    public async Task plan_again_after_a_local_observation_is_recorded()
    {
        await using var sync = await StartedAsync(Provider());
        await sync.CyclesAsync(4);
        var settled = sync.Plans;

        await sync.ObserveAsync("new.txt");
        await sync.CyclesAsync(4);

        sync.Plans.ShouldBeGreaterThan(settled);
    }

    [Fact]
    public async Task plan_again_after_an_operation_outcome_is_recorded()
    {
        await using var sync = await StartedAsync(Provider());
        await sync.CyclesAsync(4);
        var operations = sync.Host.Services.GetRequiredService<IOperationStore>();
        var claimed = (await operations.ClaimNextAsync(DateTimeOffset.UtcNow, 1, Token)).ShouldBeOfType<Ok<IReadOnlyList<Operation>, StoreError>>().Value.ShouldHaveSingleItem();
        await sync.CyclesAsync(4);
        var settled = sync.Plans;

        await operations.FailAsync(claimed.Id, "forbidden", null, Token);
        await sync.CyclesAsync(4);

        sync.Plans.ShouldBeGreaterThan(settled);
    }

    [Fact]
    public async Task plan_again_after_a_folder_is_added_to_the_selection()
    {
        await using var sync = await StartedAsync(Provider());
        await sync.CyclesAsync(4);
        var settled = sync.Plans;

        await sync.Host.Services.GetRequiredService<ISyncScopeStore>().AddAsync(new SyncScope(sync.Job.Id, new RemoteItemId("music")), Token);
        await sync.CyclesAsync(4);

        sync.Plans.ShouldBeGreaterThan(settled);
    }

    [Fact]
    public async Task plan_every_cycle_while_the_delta_applies_changes()
    {
        var provider = Provider(new ProviderChange(ChangeKind.Modified, new RemoteItemId("a"), StubCloudProvider.Item("a")));
        await using var sync = await StartedAsync(provider);
        await sync.CyclesAsync(4);
        var settled = sync.Plans;

        await sync.CyclesAsync(4);

        sync.Plans.ShouldBeGreaterThanOrEqualTo(settled + 3);
    }

    [Fact]
    public async Task plan_again_after_planning_failed_with_nothing_written()
    {
        var plans = new FailingOncePlanStore();
        await using var sync = await StartedAsync(Provider(), services =>
        {
            var registered = services.Single(service => service.ServiceType == typeof(IPlanStore));
            services.Remove(registered);
            services.AddSingleton<IPlanStore>(provider => plans.Wrapping((IPlanStore)ActivatorUtilities.CreateInstance(provider, registered.ImplementationType!)));
        });

        await sync.CyclesAsync(6);

        plans.Saves.ShouldBeGreaterThanOrEqualTo(2);
        sync.Plans.ShouldBeGreaterThanOrEqualTo(1);
    }

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public async Task keep_retrying_a_refused_folder_removal_while_planning_is_skipped()
    {
        if (OperatingSystem.IsWindows()) Assert.Skip("Needs Unix file modes to make the disk refuse the removal.");

        var parent = Directory.CreateDirectory(Path.Combine(localRoot, "parent")).FullName;
        var gone = Directory.CreateDirectory(Path.Combine(parent, "gone")).FullName;
        var provider = new StubCloudProvider
        {
            SnapshotResult = new Ok<ProviderSnapshotPage, ProviderError>(new ProviderSnapshotPage([StubCloudProvider.Folder("gone", "parent/gone")], null, new DeltaToken("delta-1"))),
            DeltaResult = new Ok<ProviderDeltaPage, ProviderError>(new ProviderDeltaPage([], DeltaToken: new DeltaToken("delta-1")))
        };
        File.SetUnixFileMode(parent, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            await using var sync = await StartedAsync(provider);
            await sync.CyclesAsync(4);
            await sync.Host.Services.GetRequiredService<IItemIndexStore>().ApplyDeltaPageAsync(new SyncScope(sync.Job.Id, new RemoteItemId("root")), [new ProviderChange(ChangeKind.Deleted, new RemoteItemId("gone"))], new DeltaToken("delta-1"), DateTimeOffset.UtcNow, Token);
            await sync.CyclesAsync(4);
            var settled = sync.Plans;
            Directory.Exists(gone).ShouldBeTrue();

            File.SetUnixFileMode(parent, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            await sync.CyclesAsync(2);

            Directory.Exists(gone).ShouldBeFalse();
            sync.Plans.ShouldBeInRange(settled, settled + 1);
        }
        finally
        {
            File.SetUnixFileMode(parent, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    private static StubCloudProvider Provider(params ProviderChange[] changes)
        => new()
        {
            SnapshotResult = new Ok<ProviderSnapshotPage, ProviderError>(new ProviderSnapshotPage([StubCloudProvider.Item("a")], null, new DeltaToken("delta-1"))),
            DeltaResult = new Ok<ProviderDeltaPage, ProviderError>(new ProviderDeltaPage(changes, DeltaToken: new DeltaToken("delta-1")))
        };

    private async Task<RunningSync> StartedAsync(StubCloudProvider provider, Action<IServiceCollection>? configure = null, bool observeLocalA = false)
    {
        var logs = new EventCapturingLoggerProvider();
        var configuration = new Dictionary<string, string?> { [$"{DeltaPollingOptions.ConfigurationSection}:{nameof(DeltaPollingOptions.Interval)}"] = "00:00:00.050" };
        var host = DaemonTestHost.Create(configureServices: services =>
        {
            services.RemoveAll<ICloudProvider>().AddSingleton<ICloudProvider>(provider).AddSingleton<ILoggerProvider>(logs);
            configure?.Invoke(services);
        }, configuration: configuration);
        var account = await host.AddAccountAsync("id", AccountStatus.Connected, Token);
        var job = await host.AddJobAsync(account, localRoot, Token);
        await host.Services.GetRequiredService<ISyncScopeStore>().AddAsync(new SyncScope(job.Id, new RemoteItemId("root")), Token);
        var sync = new RunningSync(host, job, provider, logs);
        if (observeLocalA) await sync.ObserveAsync("a");
        await host.Services.GetRequiredService<SyncRunner>().StartAsync(job.Id, Token);

        return sync;
    }

    private sealed class RunningSync(DaemonTestHost host, SyncJob job, StubCloudProvider provider, EventCapturingLoggerProvider logs) : IAsyncDisposable
    {
        public DaemonTestHost Host => host;

        public SyncJob Job => job;

        public int Plans => logs.Entries.Count(entry => entry.EventId == JobPlannedEvent && entry.Category.EndsWith(nameof(SyncPlanner), StringComparison.Ordinal));

        public async Task ObserveAsync(string path)
            => await host.Services.GetRequiredService<ILocalObservationStore>().RecordAsync(job.Id, [new LocalSnapshot(new RelativePath(path), 5, DateTimeOffset.UnixEpoch.AddDays(1), null, null)], [], DateTimeOffset.UtcNow, Token);

        public async Task CyclesAsync(int cycles)
        {
            var target = provider.DeltaCalls + cycles + 1;
            var deadline = DateTimeOffset.UtcNow.AddSeconds(20);
            while (provider.DeltaCalls < target && DateTimeOffset.UtcNow < deadline) await Task.Delay(10, Token);

            provider.DeltaCalls.ShouldBeGreaterThanOrEqualTo(target);
        }

        public async ValueTask DisposeAsync()
        {
            await host.Services.GetRequiredService<SyncRunner>().StopAsync(job.Id, CancellationToken.None);
            await host.DisposeAsync();
        }
    }

    private sealed class FailingOncePlanStore : IPlanStore
    {
        private IPlanStore? inner;
        private int saves;

        public int Saves => Volatile.Read(ref saves);

        public IPlanStore Wrapping(IPlanStore store)
        {
            inner = store;

            return this;
        }

        public Task<Result<IReadOnlyList<ConflictId>, StoreError>> SaveAsync(PlanBatch batch, CancellationToken cancellationToken)
            => Interlocked.Increment(ref saves) == 1
                ? Task.FromResult<Result<IReadOnlyList<ConflictId>, StoreError>>(new Fail<IReadOnlyList<ConflictId>, StoreError>(new StorageFailed("disk full")))
                : inner!.SaveAsync(batch, cancellationToken);
    }
}
