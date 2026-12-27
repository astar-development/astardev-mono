using AStarDev.CloudSync.Daemon.Startup;
using AStarDev.CloudSync.IPC;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.CloudSync.Daemon.TestsUnit.IPC;

public sealed class IpcHostedServiceShould
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static IpcHostedService Create(FakeIpcServer server)
    {
        var services = DaemonTestHost.CreateWith(new StubCloudProvider()).Services;

        return new IpcHostedService(server, services.GetServices<IIpcRouteGroup>(), Progress(server));
    }

    private static StartupProgress Progress(FakeIpcServer server) => new(server, TimeProvider.System, NullLogger<StartupProgress>.Instance);

    [Fact]
    public async Task stop_the_server_when_stopped()
    {
        var server = new FakeIpcServer([]);
        var service = Create(server);

        await service.StopAsync(Token);

        server.Stopped.ShouldBeTrue();
    }

    [Fact]
    public async Task honour_cancellation_when_starting()
    {
        var service = Create(new FakeIpcServer([]));
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => service.StartAsync(source.Token));
    }

    [Fact]
    public async Task honour_cancellation_when_stopping()
    {
        var service = Create(new FakeIpcServer([]));
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => service.StopAsync(source.Token));
    }

    [Fact]
    public async Task report_the_daemon_running_once_every_handler_is_mapped()
    {
        var server = new FakeIpcServer([]);
        var service = Create(server);

        await service.StartAsync(Token);

        server.Published.OfType<DaemonStatusChanged>().Select(changed => (changed.Status.State, changed.Status.Step)).ShouldBe([(DaemonState.Starting, StartupStep.AcceptingConnections), (DaemonState.Running, StartupStep.Ready)]);
    }

    [Fact]
    public async Task answer_every_request_once_started()
    {
        var server = new FakeIpcServer([]);
        var service = Create(server);

        await service.StartAsync(Token);

        server.Answers<GetSettings>().ShouldBeTrue();
        server.Handles<SetSyncScopeSelection>().ShouldBeTrue();
    }

    [Fact]
    public async Task map_exactly_the_ipc_commands_and_queries_each_once()
    {
        var server = new FakeIpcServer([]);
        await using var host = DaemonTestHost.Create(configureServices: services => services.RemoveAll<IIpcServer>().AddSingleton<IIpcServer>(server));
        var service = host.Services.GetServices<IHostedService>().OfType<IpcHostedService>().Single();

        await service.StartAsync(Token);

        server.Mapped.Select(type => type.Name).Order().ShouldBe(new[]
        {
            typeof(ConnectAccount),
            typeof(DisconnectAccount),
            typeof(GetAccounts),
            typeof(GetRemoteRootSummary),
            typeof(GetDriveInfo),
            typeof(GetRemoteFolders),
            typeof(CreateSyncJob),
            typeof(AddSyncScope),
            typeof(SetSyncScopeSelection),
            typeof(AddLocalFolderScope),
            typeof(RemoveSyncScope),
            typeof(GetSyncJobs),
            typeof(GetSyncScopes),
            typeof(StartSync),
            typeof(StopSync),
            typeof(PauseSync),
            typeof(ResumeSync),
            typeof(StopDaemon),
            typeof(GetActivities),
            typeof(GetConflicts),
            typeof(GetDeadLetters),
            typeof(RetryOperation),
            typeof(IgnoreOperation),
            typeof(ResolveAllDeadLetters),
            typeof(ResolveConflict),
            typeof(GetSettings),
            typeof(SetSetting),
            typeof(SetAccountConcurrency),
            typeof(GetSyncStatus),
            typeof(GetDashboardSnapshot),
            typeof(GetHistory),
            typeof(GetQueue),
            typeof(GetLogs),
            typeof(GetTraces),
            typeof(GetDiagnostics),
            typeof(GetMetrics),
            typeof(GetProviders),
            typeof(GetAudit),
            typeof(ExportHistory),
            typeof(ExportAudit),
            typeof(GetClassificationTerms),
            typeof(GetTermFiles),
            typeof(ListUserFileTags),
            typeof(SearchFiles),
            typeof(GetSearchCategories),
            typeof(GetFileStatistics),
            typeof(ListImageFiles),
            typeof(GetDuplicateGroups),
            typeof(GetDuplicateCopies),
            typeof(RemoveDuplicateCopies),
            typeof(GetDuplicateRemoval),
            typeof(GetDuplicateRemovalSupport),
            typeof(GetClassificationSuggestions),
            typeof(ExportClassification),
            typeof(ImportClassification),
            typeof(GetClassificationImportSummary),
            typeof(StartReclassify),
            typeof(GetReclassifyStatus),
            typeof(AssignTerm),
            typeof(PromoteSuggestion),
            typeof(IgnoreSuggestion),
            typeof(CreateCategory),
            typeof(RenameCategory),
            typeof(DeleteCategory),
            typeof(CreateTerm),
            typeof(UpdateTerm),
            typeof(DeleteTerm),
            typeof(TagFilesByPath),
            typeof(UntagFilesByPath),
            typeof(GetFileTagging)
        }.Select(type => type.Name).Order());
    }

    [Fact]
    public async Task map_every_route_group_before_reporting_running()
    {
        var server = new FakeIpcServer([]);
        var first = new ProbeRouteGroup(server);
        var second = new ProbeRouteGroup(server);
        var service = new IpcHostedService(server, [first, second], Progress(server));

        await service.StartAsync(Token);

        first.StatesWhenMapped.ShouldBe([DaemonState.Starting]);
        second.StatesWhenMapped.ShouldBe([DaemonState.Starting]);
    }

    [Fact]
    public void keep_every_route_group_constructor_within_eight_parameters()
    {
        var groups = typeof(IIpcRouteGroup).Assembly.GetTypes().Where(type => type.IsClass && type.IsAssignableTo(typeof(IIpcRouteGroup))).ToList();

        groups.ShouldNotBeEmpty();
        groups.ShouldAllBe(type => type.GetConstructors().All(constructor => constructor.GetParameters().Length <= 8));
    }

    [Fact]
    public async Task register_every_route_group_exactly_once()
    {
        var implemented = typeof(IIpcRouteGroup).Assembly.GetTypes().Where(type => type.IsClass && type.IsAssignableTo(typeof(IIpcRouteGroup)));

        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());

        var registered = host.Services.GetServices<IIpcRouteGroup>().Select(group => group.GetType());

        registered.Select(type => type.Name).Order().ShouldBe(implemented.Select(type => type.Name).Order());
    }

    private sealed class ProbeRouteGroup(FakeIpcServer server) : IIpcRouteGroup
    {
        public List<DaemonState> StatesWhenMapped { get; } = [];

        public void Map(IIpcServer target) => StatesWhenMapped.Add(server.Published.OfType<DaemonStatusChanged>().Last().Status.State);
    }
}
