using AStarDev.CloudSync.Errors;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Activity;
using AStarDev.CloudSync.Presentation.Application;
using AStarDev.CloudSync.Presentation.Audit;
using AStarDev.CloudSync.Presentation.Classifications;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Conflicts;
using AStarDev.CloudSync.Presentation.Dashboard;
using AStarDev.CloudSync.Presentation.Diagnostics;
using AStarDev.CloudSync.Presentation.Errors;
using AStarDev.CloudSync.Presentation.Exports;
using AStarDev.CloudSync.Presentation.Home;
using AStarDev.CloudSync.Presentation.History;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.CloudSync.Presentation.Queue;
using AStarDev.CloudSync.Presentation.Search;
using AStarDev.CloudSync.Presentation.Platform;
using AStarDev.CloudSync.Presentation.Providers;
using AStarDev.CloudSync.Presentation.Settings;
using AStarDev.CloudSync.Presentation.SyncScopes;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AStarDev.CloudSync.Presentation.Composition;

/// <summary>The services both user interfaces share, so the Avalonia UI and the web UI talk to the daemon and word their text the same way.</summary>
internal static class PresentationServiceCollectionExtensions
{
    private static readonly TimeSpan initialRetryDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan maxRetryDelay = TimeSpan.FromSeconds(30);
    private static readonly Lazy<IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>> texts = new(LoadTexts);

    /// <summary>
    /// Registers the daemon connection, startup messages, status bar, localisation, export command, the account-setup view models, the refresh and settings listeners and the shared screens with <paramref name="lifetime"/>.
    /// The client factory, <see cref="TimeProvider"/> and the embedded texts are process-wide singletons whatever the lifetime.
    /// </summary>
    /// <remarks>
    /// The Avalonia UI passes <see cref="ServiceLifetime.Singleton"/>: one process is one window.
    /// The web UI passes <see cref="ServiceLifetime.Scoped"/>: one scope is one browser tab, which then owns its own daemon connection.
    /// The caller registers an <see cref="IExportSink"/> and an <see cref="IFilePicker"/>, because only it knows how to hand a file to the user or take one from them, and a <c>Func&lt;INavigationService&gt;</c>, because only it knows how to move between screens.
    /// It also registers an <see cref="IFolderPicker"/>, an <c>IThemeService</c> and a <c>Func&lt;INotificationService&gt;</c> for the Settings and Providers screens.
    /// <c>RefreshCoordinator</c> and <c>SettingsStartup</c> start listening when first resolved, so the caller resolves each once per lifetime.
    /// Each shared screen is registered as itself and as an <see cref="IScreen"/>, the same instance within one lifetime.
    /// </remarks>
    /// <param name="services">The collection to add to.</param>
    /// <param name="lifetime">The lifetime of the stateful presentation services.</param>
    /// <param name="post">Runs an action on the thread that owns the presentation state. Resolved per lifetime, so a scope can post to its own renderer.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddCloudSyncPresentation(this IServiceCollection services, ServiceLifetime lifetime, Func<IServiceProvider, Action<Action>> post)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<Func<IIpcClient>>(_ =>
        {
            var socketPath = DaemonSocketPath.Resolve(Environment.GetEnvironmentVariable(PresentationConstants.XdgRuntimeDirEnvironmentVariable));

            return () => UnixSocketIpc.CreateClient(socketPath);
        });

        services.Add(new ServiceDescriptor(typeof(ICultureService), provider => new CultureService(LocalisationService.DefaultLanguage, provider.GetRequiredService<TimeProvider>()), lifetime));
        services.Add(new ServiceDescriptor(typeof(ILocalisationService), provider => new LocalisationService(provider.GetRequiredService<ICultureService>(), texts.Value, LocalisationService.DefaultLanguage), lifetime));
        services.Add(new ServiceDescriptor(typeof(ConnectionViewModel), provider => new ConnectionViewModel(provider.GetRequiredService<Func<IIpcClient>>(), initialRetryDelay, maxRetryDelay, post(provider)), lifetime));
        services.Add(new ServiceDescriptor(typeof(StartupMessagesViewModel), provider => new StartupMessagesViewModel(provider.GetRequiredService<ConnectionViewModel>(), provider.GetRequiredService<ILocalisationService>(), provider.GetRequiredService<TimeProvider>(), post(provider)), lifetime));
        services.Add(new ServiceDescriptor(typeof(StatusBarViewModel), provider => new StatusBarViewModel(provider.GetRequiredService<ConnectionViewModel>(), provider.GetRequiredService<ILocalisationService>(), provider.GetRequiredService<ICultureService>()), lifetime));
        services.Add(new ServiceDescriptor(typeof(ExportCommand), typeof(ExportCommand), lifetime));
        services.Add(new ServiceDescriptor(typeof(IDashboardSource), provider => new IpcDashboardSource(provider.GetRequiredService<Func<IIpcClient>>()), lifetime));
        services.Add(new ServiceDescriptor(
            typeof(DashboardViewModel),
            provider => ActivatorUtilities.CreateInstance<DashboardViewModel>(provider, post(provider)),
            lifetime));
        services.Add(new ServiceDescriptor(typeof(IScreen), provider => provider.GetRequiredService<DashboardViewModel>(), lifetime));
        AddScreen<ActivityViewModel>(services, lifetime);
        AddScreen<ConflictsViewModel>(services, lifetime);
        AddScreen<SearchViewModel>(services, lifetime);
        AddScreen<QueueViewModel>(services, lifetime);
        AddScreen<HistoryViewModel>(services, lifetime);
        AddScreen<ClassificationsViewModel>(services, lifetime);
        AddScreen<AuditViewModel>(services, lifetime);
        AddScreen<DiagnosticsViewModel>(services, lifetime);
        AddScreen<MetricsViewModel>(services, lifetime);
        AddScreen<LogsViewModel>(services, lifetime);
        AddScreen<TracesViewModel>(services, lifetime);
        AddAccountSetup(services, lifetime);
        AddScreen<ProvidersViewModel>(services, lifetime);
        AddScreen<SettingsViewModel>(services, lifetime);
        services.Add(new ServiceDescriptor(typeof(RefreshCoordinator), typeof(RefreshCoordinator), lifetime));
        services.Add(new ServiceDescriptor(typeof(SettingsStartup), typeof(SettingsStartup), lifetime));

        return services;
    }

    private static void AddAccountSetup(IServiceCollection services, ServiceLifetime lifetime)
    {
        services.Add(new ServiceDescriptor(typeof(IpcProvidersSource), provider => new IpcProvidersSource(provider.GetRequiredService<Func<IIpcClient>>()), lifetime));
        services.Add(new ServiceDescriptor(typeof(IProviderCatalogue), typeof(IpcProviderCatalogue), lifetime));
        services.Add(new ServiceDescriptor(typeof(IProviderInsightsSource), typeof(IpcProviderInsightsSource), lifetime));
        services.Add(new ServiceDescriptor(typeof(ConnectViewModel), provider => new ConnectViewModel(provider.GetRequiredService<Func<IIpcClient>>(), provider.GetRequiredService<ILocalisationService>()), lifetime));
        services.Add(new ServiceDescriptor(typeof(AccountsViewModel), provider => new AccountsViewModel(provider.GetRequiredService<Func<IIpcClient>>()), lifetime));
        services.Add(new ServiceDescriptor(typeof(ScopeSelectionViewModel), provider => new ScopeSelectionViewModel(provider.GetRequiredService<Func<IIpcClient>>(), provider.GetRequiredService<IFolderPicker>()), lifetime));
        services.Add(new ServiceDescriptor(typeof(FolderTreeViewModel), provider => new FolderTreeViewModel(provider.GetRequiredService<Func<IIpcClient>>(), provider.GetRequiredService<ScopeSelectionViewModel>()), lifetime));
        services.Add(new ServiceDescriptor(typeof(AccountSetupViewModels), typeof(AccountSetupViewModels), lifetime));
    }

    private static void AddScreen<TScreen>(IServiceCollection services, ServiceLifetime lifetime)
        where TScreen : class, IScreen
    {
        services.Add(new ServiceDescriptor(typeof(TScreen), typeof(TScreen), lifetime));
        services.Add(new ServiceDescriptor(typeof(IScreen), provider => provider.GetRequiredService<TScreen>(), lifetime));
    }

    private static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> LoadTexts() => LocalisationCatalogue.LoadAll(typeof(LocalisationCatalogue).Assembly).Match(
        resources => resources,
        error => throw new InvalidOperationException($"The embedded localisation resources are invalid: {error.Value}").WithHelpLink(UiErrorCodes.LocalisationResourcesInvalid));
}
