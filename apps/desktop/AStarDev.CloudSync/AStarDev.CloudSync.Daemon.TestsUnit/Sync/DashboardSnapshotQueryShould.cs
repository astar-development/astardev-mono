using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AStarDev.CloudSync.Daemon.TestsUnit.Sync;

public sealed class DashboardSnapshotQueryShould
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<DashboardView> SnapshotAsync(DaemonTestHost host)
    {
        var result = await host.Services.GetRequiredService<DashboardSnapshotQuery>().HandleAsync(new GetDashboardSnapshot(), Token);

        return result.ShouldBeOfType<Ok<DashboardView, IpcError>>().Value;
    }

    private static async Task<(DaemonTestHost Host, SyncJob Job)> HostWithJobAsync(RecordingIpcServer? server = null, TimeProvider? clock = null)
    {
        var host = DaemonTestHost.Create(configureServices: services => services.RemoveAll<ICloudProvider>().AddSingleton<ICloudProvider>(new StubCloudProvider())
            .RemoveAll<IIpcServer>().AddSingleton<IIpcServer>(server ?? new RecordingIpcServer())
            .RemoveAll<TimeProvider>().AddSingleton(clock ?? TimeProvider.System));
        var account = await host.AddAccountAsync("id", AccountStatus.Connected, Token);

        return (host, await host.AddJobAsync(account, "/tmp/cloudsync-dashboard", Token));
    }

    [Fact]
    public async Task list_every_account_as_a_provider_even_when_they_share_a_provider_type()
    {
        var (host, _) = await HostWithJobAsync();
        await using var _ = host;
        await host.AddAccountAsync("second", AccountStatus.ReauthenticationRequired, Token);

        var dashboard = await SnapshotAsync(host);

        dashboard.Providers.ShouldBe([new DashboardProviderView("id@example.com", ProviderHealthState.Healthy), new DashboardProviderView("second@example.com", ProviderHealthState.Degraded)]);
    }

    [Fact]
    public async Task report_counts_from_the_stores()
    {
        var (host, job) = await HostWithJobAsync();
        await using var _ = host;
        await host.AddOperationAsync(job, OperationStatus.DeadLetter, Token);
        await host.AddOperationAsync(job, OperationStatus.Running, Token);
        await host.AddOperationAsync(job, OperationStatus.Pending, Token);
        await host.AddOperationAsync(job, OperationStatus.Pending, Token);

        var dashboard = await SnapshotAsync(host);

        dashboard.Pending.ShouldBe(2);
        dashboard.Running.ShouldBe(1);
        dashboard.Failed.ShouldBe(1);
        dashboard.Errors.ShouldBe(1);
        dashboard.Conflicts.ShouldBe(0);
        dashboard.Providers.ShouldBe([new DashboardProviderView("id@example.com", ProviderHealthState.Healthy)]);
        dashboard.Stage.ShouldBe(DashboardStage.ExecuteQueue);
    }

    [Fact]
    public async Task count_a_job_that_stopped_on_an_error_as_an_error()
    {
        var (host, job) = await HostWithJobAsync();
        await using var _ = host;
        await host.Services.GetRequiredService<ICrawlProgressSink>().ReportAsync(new CrawlProgress(job.Id, new RemoteItemId("docs"), 0, false, Failed: true), Token);

        (await SnapshotAsync(host)).Errors.ShouldBe(1);
    }

    [Fact]
    public async Task report_no_account_when_none_is_connected()
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        await host.InitialiseDatabaseAsync(Token);

        var dashboard = await SnapshotAsync(host);

        dashboard.Setup.ShouldBe(DashboardSetup.NoAccount);
        dashboard.Stage.ShouldBeNull();
    }

    [Fact]
    public async Task report_no_folders_when_the_account_has_no_selected_folder()
    {
        var (host, _) = await HostWithJobAsync();
        await using var _ = host;

        var dashboard = await SnapshotAsync(host);

        dashboard.Setup.ShouldBe(DashboardSetup.NoFolders);
        dashboard.Stage.ShouldBeNull();
    }

    [Fact]
    public async Task report_ready_with_no_stage_before_any_sync_has_run()
    {
        var (host, job) = await HostWithJobAsync();
        await using var _ = host;
        await host.Services.GetRequiredService<ISyncScopeStore>().AddAsync(new SyncScope(job.Id, new RemoteItemId("docs")), Token);

        var dashboard = await SnapshotAsync(host);

        dashboard.Setup.ShouldBe(DashboardSetup.Ready);
        dashboard.Stage.ShouldBeNull();
    }

    [Theory]
    [InlineData(-1, "QueueDrained,SyncScopeUpdated")]
    [InlineData(1, "SyncScopeUpdated,QueueDrained")]
    public async Task order_events_by_the_latest_scope_change_and_the_last_queued_operation(int scopeChangeSecondsAfterQueued, string expected)
    {
        var (host, job) = await HostWithJobAsync();
        await using var _ = host;
        var finished = await host.AddOperationAsync(job, OperationStatus.Running, Token);
        await host.Services.GetRequiredService<IOperationStore>().CompleteAsync(finished.Id, Token);
        var journal = host.Services.GetRequiredService<IEventJournal>();
        foreach (var occurred in new[] { finished.CreatedUtc.AddSeconds(-60), finished.CreatedUtc.AddSeconds(scopeChangeSecondsAfterQueued) })
            await journal.AppendAsync(new JournalEntry(Guid.NewGuid(), occurred.AddDays(1), "SyncScopeAdded", job.Id.Value, "{}"), Token);
        await host.Services.GetRequiredService<IOperationStore>().EnqueueAsync(finished with { Id = new OperationId(Guid.NewGuid()), Status = OperationStatus.Completed, CreatedUtc = finished.CreatedUtc.AddDays(1) }, Token);

        var dashboard = await SnapshotAsync(host);

        dashboard.Events.ShouldBe(expected.Split(','));
    }

    [Fact]
    public async Task send_as_many_commands_for_many_jobs_as_for_few()
    {
        var commands = new CommandCounter();
        await using var host = DaemonTestHost.Create(configureServices: services => services.RemoveAll<ICloudProvider>().AddSingleton<ICloudProvider>(new StubCloudProvider()).ConfigureDbContext<CloudSyncDbContext>(options => options.AddInterceptors(commands)));
        var account = await host.AddAccountAsync("id", AccountStatus.Connected, Token);
        await host.AddJobAsync(account, "/tmp/cloudsync-dashboard-1", Token);
        await SnapshotAsync(host);
        await host.AddJobAsync(account, "/tmp/cloudsync-dashboard-2", Token);
        var forTwo = await CommandsOfASnapshotAsync(host, commands);
        for (var index = 3; index <= 6; index++) await host.AddJobAsync(account, $"/tmp/cloudsync-dashboard-{index}", Token);

        var forSix = await CommandsOfASnapshotAsync(host, commands);

        forSix.ShouldBe(forTwo);
    }

    private static async Task<int> CommandsOfASnapshotAsync(DaemonTestHost host, CommandCounter commands)
    {
        commands.Reset();
        await SnapshotAsync(host);

        return commands.Commands;
    }

    [Fact]
    public async Task report_the_running_operations()
    {
        var (host, job) = await HostWithJobAsync();
        await using var _ = host;
        await host.AddOperationAsync(job, OperationStatus.Running, Token);
        await host.AddOperationAsync(job, OperationStatus.Pending, Token);

        var dashboard = await SnapshotAsync(host);

        dashboard.Activities.Select(activity => activity.Type).ShouldBe(["UploadFile"]);
    }

    [Fact]
    public async Task report_the_crawl_progress_with_the_activity_estimate()
    {
        var clock = new ManualTimeProvider(DateTimeOffset.UnixEpoch);
        var (host, job) = await HostWithJobAsync(clock: clock);
        await using var _ = host;
        var sink = host.Services.GetRequiredService<ICrawlProgressSink>();
        await sink.ReportAsync(new CrawlProgress(job.Id, new RemoteItemId("docs"), 0, false, 100), Token);
        clock.Advance(TimeSpan.FromSeconds(5));
        await sink.ReportAsync(new CrawlProgress(job.Id, new RemoteItemId("docs"), 40, false, 100), Token);

        var dashboard = await SnapshotAsync(host);

        dashboard.ItemsAnalysed.ShouldBe(40);
        dashboard.ItemsTotal.ShouldBe(100);
        dashboard.ItemsPerSecond.ShouldBe(8);
        dashboard.EstimatedRemaining.ShouldBe(TimeSpan.FromSeconds(8));
        host.Services.GetRequiredService<ActivityTracker>().Current().Activities.Single().EtaSeconds.ShouldBe(8);
        dashboard.Stage.ShouldBe(DashboardStage.EnumerateRemoteState);
    }

    [Fact]
    public async Task report_transfer_progress_as_completed_over_all_operations_once_indexing_has_ended()
    {
        var (host, job) = await HostWithJobAsync();
        await using var _ = host;
        var finished = await host.AddOperationAsync(job, OperationStatus.Running, Token);
        await host.Services.GetRequiredService<IOperationStore>().CompleteAsync(finished.Id, Token);
        await host.AddOperationAsync(job, OperationStatus.Pending, Token);
        await host.AddOperationAsync(job, OperationStatus.Pending, Token);

        var dashboard = await SnapshotAsync(host);

        dashboard.ItemsAnalysed.ShouldBe(1);
        dashboard.ItemsTotal.ShouldBe(3);
    }

    [Fact]
    public async Task report_the_transfer_rate_and_time_left_from_recent_completions()
    {
        var clock = new ManualTimeProvider(DateTimeOffset.UnixEpoch);
        var (host, job) = await HostWithJobAsync(clock: clock);
        await using var _ = host;
        var finished = await host.AddOperationAsync(job, OperationStatus.Running, Token);
        await host.AddOperationAsync(job, OperationStatus.Pending, Token);
        await host.AddOperationAsync(job, OperationStatus.Pending, Token);
        await SnapshotAsync(host);
        await host.Services.GetRequiredService<IOperationStore>().CompleteAsync(finished.Id, Token);
        clock.Advance(TimeSpan.FromSeconds(10));

        var dashboard = await SnapshotAsync(host);

        dashboard.ItemsPerSecond.ShouldNotBeNull().ShouldBe(0.1, 0.001);
        dashboard.EstimatedRemaining.ShouldBe(TimeSpan.FromSeconds(20));
    }

    [Fact]
    public async Task report_when_an_operation_last_completed_not_when_one_was_queued()
    {
        var clock = new ManualTimeProvider(DateTimeOffset.UnixEpoch);
        var (host, job) = await HostWithJobAsync(clock: clock);
        await using var _ = host;
        var finished = await host.AddOperationAsync(job, OperationStatus.Running, Token);
        var before = await SnapshotAsync(host);
        clock.Advance(TimeSpan.FromSeconds(10));
        await host.Services.GetRequiredService<IOperationStore>().CompleteAsync(finished.Id, Token);
        var completedAt = clock.GetUtcNow();
        await SnapshotAsync(host);
        clock.Advance(TimeSpan.FromSeconds(10));
        await host.AddOperationAsync(job, OperationStatus.Pending, Token);

        var after = await SnapshotAsync(host);

        before.LastQueueActivity.ShouldBeNull();
        after.LastQueueActivity.ShouldBe(completedAt);
    }

    [Fact]
    public async Task publish_a_change_when_the_queue_moves()
    {
        var server = new RecordingIpcServer();
        var (host, job) = await HostWithJobAsync(server);
        await using var _ = host;
        var query = host.Services.GetRequiredService<DashboardSnapshotQuery>();

        await query.PublishIfChangedAsync(Token);
        await query.PublishIfChangedAsync(Token);
        await host.AddOperationAsync(job, OperationStatus.Pending, Token);
        await query.PublishIfChangedAsync(Token);

        server.Published.OfType<DashboardChanged>().Select(changed => changed.Dashboard.Pending).ShouldBe([0, 1]);
    }

    [Fact]
    public async Task honour_cancellation()
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var query = host.Services.GetRequiredService<DashboardSnapshotQuery>();

        await Should.ThrowAsync<OperationCanceledException>(() => query.HandleAsync(new GetDashboardSnapshot(), cancelled.Token));
        await Should.ThrowAsync<OperationCanceledException>(() => query.PublishIfChangedAsync(cancelled.Token));
    }
}
