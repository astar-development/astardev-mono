using System.Diagnostics;
using AStarDev.CloudSync.Daemon.Startup;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Trace;

namespace AStarDev.CloudSync.Daemon.TestsIntegration.Host;

public sealed class DaemonServiceCollectionExtensionsShould
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task register_the_startup_stages_in_the_documented_order()
    {
        await using var host = DaemonTestHost.Create();

        host.Services.GetServices<IStartupStage>().Select(stage => stage.Name).ShouldBe(
        [
            "Process start",
            "Open status channel",
            "Infrastructure initialisation",
            "State recovery",
            "Queue recovery",
            "Background services",
            "Accept connections"
        ]);
    }

    [Fact]
    public async Task refuse_to_start_a_second_daemon_on_the_same_socket_and_leave_the_first_serving()
    {
        await using var first = DaemonTestHost.Create();
        await first.StartAsync(Token);
        await using var second = DaemonTestHost.Create(configuration: new Dictionary<string, string?> { ["Ipc:SocketPath"] = first.SocketPath });
        await using var client = UnixSocketIpc.CreateClient(first.SocketPath);

        var failure = await Should.ThrowAsync<StartupFailedException>(() => second.StartAsync(Token));
        (await client.ConnectAsync(Token)).ShouldBeOfType<Ok<Unit, IpcError>>();
        var status = (await client.QueryAsync(new GetDaemonStatus(), Token)).ShouldBeOfType<Ok<DaemonStatusView, IpcError>>().Value;
        await first.StopAsync(Token);

        failure.Error.StageName.ShouldBe("Process start");
        status.State.ShouldBe(DaemonState.Running);
    }

    [Fact]
    public async Task register_onedrive_as_the_cloud_provider()
    {
        await using var host = DaemonTestHost.Create();

        host.Services.GetRequiredService<ICloudProvider>().GetType().FullName.ShouldBe("AStarDev.CloudSync.OneDrive.OneDriveProvider");
    }

    [Fact]
    public async Task register_the_sync_engine_with_the_ipc_progress_sink()
    {
        await using var host = DaemonTestHost.Create();

        host.Services.GetRequiredService<SyncEngine.SyncRunner>().ShouldBeSameAs(host.Services.GetRequiredService<SyncEngine.SyncRunner>());
        host.Services.GetRequiredService<SyncEngine.ICrawlProgressSink>().ShouldBeOfType<IpcCrawlProgressSink>();
    }

    [Fact]
    public async Task register_the_sync_job_runners_over_the_sync_engine_singletons()
    {
        await using var host = DaemonTestHost.Create();

        var runners = host.Services.GetRequiredService<SyncJobRunners>();

        runners.Crawl.ShouldBeSameAs(host.Services.GetRequiredService<SyncEngine.SyncRunner>());
        runners.Observation.ShouldBeSameAs(host.Services.GetRequiredService<SyncEngine.LocalObservationRunner>());
        runners.Scheduler.ShouldBeSameAs(host.Services.GetRequiredService<SyncEngine.OperationScheduler>());
    }

    [Fact]
    public async Task reconnect_stored_accounts_before_the_daemon_accepts_connections()
    {
        var provider = new StubCloudProvider();
        await using var host = DaemonTestHost.CreateWith(provider);
        await host.AddAccountAsync("acct-1", Domain.AccountStatus.Connected, Token);

        await host.StartAsync(Token);
        await host.StopAsync(Token);

        provider.Reconnected.ShouldBe(["acct-1"]);
    }

    [Fact]
    public async Task register_an_ipc_route_group_for_each_responsibility()
    {
        await using var host = DaemonTestHost.Create();

        host.Services.GetServices<IIpcRouteGroup>().Select(group => group.GetType()).ShouldBe(
        [
            typeof(AccountRoutes),
            typeof(SyncJobRoutes),
            typeof(SyncControlRoutes),
            typeof(SyncStatusRoutes),
            typeof(SyncRecoveryRoutes),
            typeof(SettingsRoutes),
            typeof(AuditRoutes),
            typeof(ObservabilityRoutes),
            typeof(SearchRoutes),
            typeof(StatisticsRoutes),
            typeof(DuplicateRoutes),
            typeof(ClassificationTermRoutes),
            typeof(ClassificationTransferRoutes),
            typeof(ClassificationReclassifyRoutes)
        ]);
    }

    [Fact]
    public async Task map_the_ipc_handlers_only_after_the_startup_sequence()
    {
        await using var host = DaemonTestHost.Create();

        var hostedServices = host.Services.GetServices<IHostedService>().Select(service => service.GetType()).ToList();

        hostedServices.IndexOf(typeof(StartupHostedService)).ShouldBeGreaterThanOrEqualTo(0);
        hostedServices.IndexOf(typeof(IpcHostedService)).ShouldBeGreaterThan(hostedServices.IndexOf(typeof(StartupHostedService)));
    }

    [Fact]
    public async Task answer_get_daemon_status_on_the_configured_socket_once_started()
    {
        await using var host = DaemonTestHost.Create();
        await using var client = UnixSocketIpc.CreateClient(host.SocketPath);

        await host.StartAsync(Token);
        (await client.ConnectAsync(Token)).ShouldBeOfType<Ok<Unit, IpcError>>();
        var status = (await client.QueryAsync(new GetDaemonStatus(), Token)).ShouldBeOfType<Ok<DaemonStatusView, IpcError>>().Value;
        await host.StopAsync(Token);

        status.State.ShouldBe(DaemonState.Running);
        status.Version.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task log_the_status_query_inside_the_trace_that_the_client_started()
    {
        var logs = new TraceCapturingLoggerProvider();
        await using var host = DaemonTestHost.Create(configureServices: services => services.AddSingleton<ILoggerProvider>(logs));
        await using var client = UnixSocketIpc.CreateClient(host.SocketPath);
        using var testSource = new ActivitySource(Guid.NewGuid().ToString("N"));
        using var listener = new ActivityListener
        {
            ShouldListenTo = _ => true,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData
        };
        ActivitySource.AddActivityListener(listener);
        using var testRoot = testSource.StartActivity("test");
        await host.StartAsync(Token);
        (await client.ConnectAsync(Token)).ShouldBeOfType<Ok<Unit, IpcError>>();

        (await client.QueryAsync(new GetDaemonStatus(), Token)).ShouldBeOfType<Ok<DaemonStatusView, IpcError>>();
        await host.StopAsync(Token);

        logs.Entries.ShouldContain(entry => entry.Category == typeof(StatusChannelStage).FullName && entry.Message.Contains("GetDaemonStatus") && entry.TraceId == testRoot!.TraceId);
    }

    [Fact]
    public async Task stop_listening_when_the_host_stops()
    {
        await using var host = DaemonTestHost.Create();
        await using var connected = UnixSocketIpc.CreateClient(host.SocketPath);
        await host.StartAsync(Token);
        (await connected.ConnectAsync(Token)).ShouldBeOfType<Ok<Unit, IpcError>>();

        await host.StopAsync(Token);
        await connected.Disconnected.WaitAsync(Token);
        await using var late = UnixSocketIpc.CreateClient(host.SocketPath);

        (await late.ConnectAsync(Token)).ShouldBeOfType<Fail<Unit, IpcError>>();
    }

    [Fact]
    public async Task export_logs_metrics_and_traces_as_the_daemon_service()
    {
        await using var host = DaemonTestHost.Create();
        await host.StartAsync(Token);
        using var source = new ActivitySource("AStarDev.CloudSync.Daemon");

        var serviceName = host.Services.GetRequiredService<TracerProvider>().GetResource().Attributes.ToDictionary(pair => pair.Key, pair => pair.Value)["service.name"];
        var loggerProviders = host.Services.GetServices<ILoggerProvider>().Select(provider => provider.GetType()).ToList();
        await host.StopAsync(Token);

        serviceName.ShouldBe("astardev-cloudsync-daemon");
        source.HasListeners().ShouldBeTrue();
        loggerProviders.ShouldContain(typeof(OpenTelemetryLoggerProvider));
    }

    [Fact]
    public async Task create_the_database_schema_when_the_host_starts()
    {
        await using var host = DaemonTestHost.Create();

        await host.StartAsync(Token);
        var report = await host.Services.GetRequiredService<HealthCheckService>().CheckHealthAsync(Token);
        await host.StopAsync(Token);

        host.Services.GetRequiredService<IDatabaseState>().Mode.ShouldBe(DatabaseMode.Normal);
        File.Exists(host.DatabasePath).ShouldBeTrue();
        report.Entries["database"].Status.ShouldBe(HealthStatus.Healthy);
    }

    [Fact]
    public async Task keep_serving_status_in_recovery_mode_and_report_the_database_unhealthy()
    {
        await using var host = DaemonTestHost.Create(CorruptDatabaseAt);
        await using var client = UnixSocketIpc.CreateClient(host.SocketPath);

        await host.StartAsync(Token);
        (await client.ConnectAsync(Token)).ShouldBeOfType<Ok<Unit, IpcError>>();
        var status = await client.QueryAsync(new GetDaemonStatus(), Token);
        var report = await host.Services.GetRequiredService<HealthCheckService>().CheckHealthAsync(Token);
        await host.StopAsync(Token);

        status.ShouldBeOfType<Ok<DaemonStatusView, IpcError>>();
        host.Services.GetRequiredService<IDatabaseState>().Mode.ShouldBe(DatabaseMode.Recovery);
        report.Entries["database"].Status.ShouldBe(HealthStatus.Unhealthy);
    }

    private static void CorruptDatabaseAt(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, new string('x', 8192));
    }
}
