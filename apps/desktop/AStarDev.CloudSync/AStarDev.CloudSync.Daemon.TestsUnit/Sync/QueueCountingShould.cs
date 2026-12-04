using System.Data.Common;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace AStarDev.CloudSync.Daemon.TestsUnit.Sync;

public sealed class QueueCountingShould
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task count_the_queue_once_per_publisher_tick_however_often_it_is_written()
    {
        var counts = new OperationGroupings();
        await using var host = HostOf(counts, new RecordingIpcServer(), services => services.RemoveAll<IDatabaseWrites>().AddSingleton<IDatabaseWrites>(new AlwaysWritten()));
        var account = await host.AddAccountAsync("id", AccountStatus.Connected, Token);
        var job = await host.AddJobAsync(account, "/tmp/cloudsync-counting", Token);
        await host.AddOperationAsync(job, OperationStatus.Running, Token);
        counts.Reset();

        await PublisherOf(host).PublishAsync(Token);

        counts.Count.ShouldBe(1);
    }

    [Fact]
    public async Task publish_a_write_that_lands_during_a_tick_on_the_next_tick()
    {
        var counts = new OperationGroupings();
        var server = new RecordingIpcServer();
        await using var host = HostOf(counts, server);
        var account = await host.AddAccountAsync("id", AccountStatus.Connected, Token);
        var job = await host.AddJobAsync(account, "/tmp/cloudsync-counting", Token);
        counts.OnNext = () => host.AddOperationAsync(job, OperationStatus.Pending, Token);
        var publisher = PublisherOf(host);

        await publisher.PublishAsync(Token);
        await publisher.PublishAsync(Token);

        server.Published.OfType<QueueChanged>().Last().Queue.Pending.ShouldBe(1);
        server.Published.OfType<SyncStatusChanged>().Last().Status.QueueDepth.ShouldBe(1);
        server.Published.OfType<DashboardChanged>().Last().Dashboard.Pending.ShouldBe(1);
    }

    [Fact]
    public async Task not_count_the_queue_after_each_operation()
    {
        var counts = new OperationGroupings();
        await using var host = HostOf(counts, new RecordingIpcServer());
        var account = await host.AddAccountAsync("id", AccountStatus.Connected, Token);
        var job = await host.AddJobAsync(account, "/tmp/cloudsync-counting", Token);
        await host.AddOperationAsync(job, OperationStatus.Pending, Token);
        counts.Reset();

        await host.Services.GetRequiredService<OperationScheduler>().RunOnceAsync(Token);

        counts.Count.ShouldBe(0);
    }

    private static QueuePublisher PublisherOf(DaemonTestHost host) => host.Services.GetServices<IHostedService>().OfType<QueuePublisher>().Single();

    private static DaemonTestHost HostOf(OperationGroupings counts, RecordingIpcServer server, Action<IServiceCollection>? configure = null)
        => DaemonTestHost.Create(configureServices: services =>
        {
            services.RemoveAll<ICloudProvider>().AddSingleton<ICloudProvider>(new StubCloudProvider()).RemoveAll<IIpcServer>().AddSingleton<IIpcServer>(server).ConfigureDbContext<CloudSyncDbContext>(options => options.AddInterceptors(counts));
            configure?.Invoke(services);
        });

    private sealed class AlwaysWritten : IDatabaseWrites
    {
        private long version;

        public long Version => Interlocked.Increment(ref version);
    }

    private sealed class OperationGroupings : DbCommandInterceptor
    {
        private int count;

        public int Count => Volatile.Read(ref count);

        public Func<Task>? OnNext { get; set; }

        public void Reset() => Interlocked.Exchange(ref count, 0);

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
        {
            if (!command.CommandText.Contains("GROUP BY", StringComparison.Ordinal) || !command.CommandText.Contains("\"Operations\"", StringComparison.Ordinal)) return result;

            Interlocked.Increment(ref count);
            if (OnNext is { } write)
            {
                OnNext = null;
                await write();
            }

            return result;
        }
    }
}
