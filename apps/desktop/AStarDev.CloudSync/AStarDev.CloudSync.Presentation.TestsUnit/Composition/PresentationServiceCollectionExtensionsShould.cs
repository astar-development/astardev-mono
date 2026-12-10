using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Activity;
using AStarDev.CloudSync.Presentation.Audit;
using AStarDev.CloudSync.Presentation.Classifications;
using AStarDev.CloudSync.Presentation.Composition;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Conflicts;
using AStarDev.CloudSync.Presentation.Dashboard;
using AStarDev.CloudSync.Presentation.Diagnostics;
using AStarDev.CloudSync.Presentation.Exports;
using AStarDev.CloudSync.Presentation.Home;
using AStarDev.CloudSync.Presentation.History;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.CloudSync.Presentation.Notifications;
using AStarDev.CloudSync.Presentation.Platform;
using AStarDev.CloudSync.Presentation.Providers;
using AStarDev.CloudSync.Presentation.Queue;
using AStarDev.CloudSync.Presentation.Search;
using AStarDev.CloudSync.Presentation.Settings;
using AStarDev.CloudSync.Presentation.SyncScopes;
using AStarDev.CloudSync.Presentation.Theming;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Presentation.TestsUnit.Composition;

public sealed class PresentationServiceCollectionExtensionsShould
{
    private static ServiceProvider Build(ServiceLifetime lifetime) => new ServiceCollection()
        .AddSingleton<Func<IIpcClient>>(() => new FakeIpcClient([], available: true))
        .AddSingleton<IExportSink>(new NoSink())
        .AddSingleton<IUriLauncher>(new FakeUriLauncher())
        .AddSingleton<IFilePicker>(new FakeFilePicker(null))
        .AddSingleton<IFolderPicker>(new FakeFolderPicker(null))
        .AddSingleton<IThemeService>(new FakeThemeService())
        .AddSingleton<Func<INotificationService>>(() => new FakeNotificationService())
        .AddSingleton<Func<INavigationService>>(() => throw new NotSupportedException())
        .AddCloudSyncPresentation(lifetime, _ => action => action())
        .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });

    [Fact]
    public void give_each_scope_its_own_connection_when_scoped()
    {
        using var provider = Build(ServiceLifetime.Scoped);
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();

        var connection = first.ServiceProvider.GetRequiredService<ConnectionViewModel>();

        connection.ShouldBeSameAs(first.ServiceProvider.GetRequiredService<ConnectionViewModel>());
        connection.ShouldNotBeSameAs(second.ServiceProvider.GetRequiredService<ConnectionViewModel>());
    }

    [Fact]
    public void share_one_connection_when_singleton()
    {
        using var provider = Build(ServiceLifetime.Singleton);
        using var scope = provider.CreateScope();

        provider.GetRequiredService<ConnectionViewModel>().ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<ConnectionViewModel>());
    }

    [Fact]
    public void resolve_the_shared_services_with_english_texts()
    {
        using var provider = Build(ServiceLifetime.Scoped);
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredService<StatusBarViewModel>().ShouldNotBeNull();
        scope.ServiceProvider.GetRequiredService<StartupMessagesViewModel>().ShouldNotBeNull();
        scope.ServiceProvider.GetRequiredService<ExportCommand>().ShouldNotBeNull();
        scope.ServiceProvider.GetRequiredService<ILocalisationService>().Get(LocalisationKey.From("Common.Trust.Healthy")).ShouldNotBe("Common.Trust.Healthy");
    }

    [Fact]
    public void register_the_shared_screens_in_the_scope()
    {
        using var provider = Build(ServiceLifetime.Scoped);
        using var scope = provider.CreateScope();

        var screens = scope.ServiceProvider.GetServices<IScreen>().ToList();

        screens.Select(screen => screen.Id).ShouldBe(
            [ScreenId.Dashboard, ScreenId.Activity, ScreenId.Conflicts, ScreenId.Queue, ScreenId.History, ScreenId.Search, ScreenId.Classifications, ScreenId.Audit, ScreenId.Diagnostics, ScreenId.Metrics, ScreenId.Logs, ScreenId.Traces, ScreenId.Providers, ScreenId.Settings],
            ignoreOrder: true);
        screens.OfType<DashboardViewModel>().Single().ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<DashboardViewModel>());
        screens.OfType<ActivityViewModel>().Single().ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<ActivityViewModel>());
        screens.OfType<ConflictsViewModel>().Single().ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<ConflictsViewModel>());
        screens.OfType<QueueViewModel>().Single().ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<QueueViewModel>());
        screens.OfType<HistoryViewModel>().Single().ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<HistoryViewModel>());
        screens.OfType<SearchViewModel>().Single().ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<SearchViewModel>());
        screens.OfType<ClassificationsViewModel>().Single().ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<ClassificationsViewModel>());
        screens.OfType<AuditViewModel>().Single().ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<AuditViewModel>());
        screens.OfType<DiagnosticsViewModel>().Single().ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<DiagnosticsViewModel>());
        screens.OfType<MetricsViewModel>().Single().ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<MetricsViewModel>());
        screens.OfType<LogsViewModel>().Single().ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<LogsViewModel>());
        screens.OfType<TracesViewModel>().Single().ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<TracesViewModel>());
        screens.OfType<ProvidersViewModel>().Single().ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<ProvidersViewModel>());
        screens.OfType<SettingsViewModel>().Single().ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<SettingsViewModel>());
    }

    [Fact]
    public void share_one_account_setup_between_the_providers_and_settings_screens_in_a_scope()
    {
        using var provider = Build(ServiceLifetime.Scoped);
        using var scope = provider.CreateScope();

        var setup = scope.ServiceProvider.GetRequiredService<AccountSetupViewModels>();

        setup.Accounts.ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<AccountsViewModel>());
        setup.Selection.ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<ScopeSelectionViewModel>());
        setup.Connection.ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<ConnectionViewModel>());
        scope.ServiceProvider.GetRequiredService<RefreshCoordinator>().ShouldNotBeNull();
        scope.ServiceProvider.GetRequiredService<SettingsStartup>().ShouldNotBeNull();
    }

    [Fact]
    public void read_the_dashboard_from_the_daemon()
    {
        using var provider = Build(ServiceLifetime.Scoped);
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredService<IDashboardSource>().ShouldBeOfType<IpcDashboardSource>();
    }

    [Fact]
    public void keep_a_client_factory_the_caller_registered_first()
    {
        Func<IIpcClient> mine = () => new FakeIpcClient([], available: true);
        using var provider = new ServiceCollection().AddSingleton(mine).AddCloudSyncPresentation(ServiceLifetime.Singleton, _ => action => action()).BuildServiceProvider();

        provider.GetRequiredService<Func<IIpcClient>>().ShouldBeSameAs(mine);
    }

    private sealed class NoSink : IExportSink
    {
        public Task<Result<Unit, ConnectFailure>> DeliverAsync(string suggestedName, Func<CancellationToken, Task<Result<byte[], ConnectFailure>>> fetch, CancellationToken cancellationToken)
            => Task.FromResult<Result<Unit, ConnectFailure>>(new Ok<Unit, ConnectFailure>(Unit.Instance));
    }
}
