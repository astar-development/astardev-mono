using AStarDev.CloudSync.Errors;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Observability;
using AStarDev.CloudSync.Presentation.Application;
using AStarDev.CloudSync.Presentation.Composition;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Exports;
using AStarDev.CloudSync.Presentation.Home;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.CloudSync.Presentation.Notifications;
using AStarDev.CloudSync.Presentation.Platform;
using AStarDev.CloudSync.Presentation.Theming;
using AStarDev.CloudSync.UI.Application;
using AStarDev.CloudSync.UI.Dashboard;
using AStarDev.CloudSync.UI.Exports;
using AStarDev.CloudSync.UI.Home;
using AStarDev.CloudSync.UI.Localisation;
using AStarDev.CloudSync.UI.Navigation;
using AStarDev.CloudSync.UI.Notifications;
using AStarDev.CloudSync.UI.Onboarding;
using AStarDev.CloudSync.UI.Platform;
using AStarDev.CloudSync.UI.Providers;
using AStarDev.CloudSync.UI.Search;
using AStarDev.CloudSync.UI.Settings;
using AStarDev.CloudSync.UI.SyncScopes;
using AStarDev.CloudSync.UI.Theming;
using AStarDev.CloudSync.UI.Tray;
using AStarDev.FunctionalParadigm;
using AStarDev.SingleInstance;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AStarDev.CloudSync.UI.Composition;

/// <summary>The UI's whole service graph in one place, so the application and the tests compose exactly the same services.</summary>
internal static class UiServiceCollectionExtensions
{
    private static readonly TimeSpan notificationAggregationWindow = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Registers telemetry, so the UI exports its IPC spans, metrics and logs to the <c>OpenTelemetry:OtlpEndpoint</c> setting the daemon uses. The UI
    /// span of a request and the daemon span it caused then share one trace. An empty endpoint exports nothing, and a malformed one fails the host when it starts.
    /// </summary>
    /// <remarks>
    /// Every class implementing <see cref="IScreen"/> in this assembly is registered as a singleton screen, so a slice adds or replaces a screen without editing this method.
    /// The daemon connection, folder picker owner, navigation, status bar, main view model and tray lifecycle are registered here too.
    /// </remarks>
    /// <example>
    /// <code>
    /// var builder = Host.CreateApplicationBuilder();
    /// builder.Services.AddCloudSyncUi();
    /// await builder.Build().StartAsync(cancellationToken);
    /// </code>
    /// </example>
    public static IServiceCollection AddCloudSyncUi(this IServiceCollection services) =>
        services
            .RegisterCoreServices()
            .RegisterFeatureServices()
            .RegisterApplicationServices()
            .RegisterNotificationServices();

    private static IServiceCollection RegisterCoreServices(this IServiceCollection services) =>
        services.AddCloudSyncTelemetry(ApplicationConstants.ServiceName)
            .AddCloudSyncPresentation(ServiceLifetime.Singleton, _ => action => Dispatcher.UIThread.Post(action))
            .AddSingleInstance()
            .AddSingleton(_ => SingleInstanceOptionsFactory.Create(DaemonSocketPath.InstanceFolder(Environment.GetEnvironmentVariable(PresentationConstants.XdgRuntimeDirEnvironmentVariable)), ApplicationConstants.InstanceName, null))
            .AddSingleton<InstanceHold>()
            .AddSingleton<IThemeService, ThemeService>();

    private static IServiceCollection RegisterFeatureServices(this IServiceCollection services) =>
        services.AddSingleton<IDashboardSource>(provider => new IpcDashboardSource(provider.GetRequiredService<Func<IIpcClient>>()))
            .AddSingleton(provider => new IpcProvidersSource(provider.GetRequiredService<Func<IIpcClient>>()))
            .AddSingleton<IProviderCatalogue, IpcProviderCatalogue>()
            .AddSingleton<IProviderInsightsSource, IpcProviderInsightsSource>()
            .AddSingleton(provider => new ConnectViewModel(provider.GetRequiredService<Func<IIpcClient>>(), provider.GetRequiredService<ILocalisationService>()))
            .AddSingleton(provider => new AccountsViewModel(provider.GetRequiredService<Func<IIpcClient>>()))
            .AddSingleton<AvaloniaShell>()
            .AddSingleton<IMainWindowHost>(provider => provider.GetRequiredService<AvaloniaShell>())
            .AddSingleton<IApplicationExit>(provider => provider.GetRequiredService<AvaloniaShell>())
            .AddSingleton<IFolderPicker, AvaloniaFolderPicker>()
            .AddSingleton<IFilePicker, AvaloniaFilePicker>()
            .AddSingleton<IUriLauncher, AvaloniaUriLauncher>()
            .AddSingleton<IExportSink, FileExportSink>()
            .AddSingleton<IThumbnailLoader, ThumbnailLoader>()
            .AddSingleton(provider => new ScopeSelectionViewModel(provider.GetRequiredService<Func<IIpcClient>>(), provider.GetRequiredService<IFolderPicker>()))
            .AddSingleton(provider => new FolderTreeViewModel(provider.GetRequiredService<Func<IIpcClient>>(), provider.GetRequiredService<ScopeSelectionViewModel>()))
            .AddSingleton<AccountSetupViewModels>()
            .AddSingleton<RefreshCoordinator>();

    private static IServiceCollection RegisterApplicationServices(this IServiceCollection services)
    {
        services.AddSingleton<Func<INavigationService>>(provider => provider.GetRequiredService<INavigationService>)
            .AddSingleton<Func<INotificationService>>(provider => provider.GetRequiredService<INotificationService>);

        foreach (var screen in typeof(App).Assembly.GetTypes().Where(type => type is { IsClass: true, IsAbstract: false } && typeof(IScreen).IsAssignableFrom(type))) services.AddSingleton(typeof(IScreen), screen);

        return services.AddSingleton<INavigationService, NavigationService>()
            .AddSingleton<SettingsStartup>()
            .AddSingleton(provider => new OnboardingViewModel(
                provider.GetRequiredService<ILocalisationService>(),
                provider.GetRequiredService<ICultureService>(),
                provider.GetRequiredService<Func<IIpcClient>>(),
                provider.GetRequiredService<Func<INavigationService>>(),
                provider.GetRequiredService<AccountSetupViewModels>()))
            .AddSingleton(provider => new MainViewModel(
                provider.GetRequiredService<INavigationService>(),
                provider.GetServices<IScreen>(),
                provider.GetRequiredService<StatusBarViewModel>(),
                provider.GetRequiredService<OnboardingViewModel>(),
                provider.GetRequiredService<ConnectionViewModel>(),
                provider.GetRequiredService<StartupMessagesViewModel>()))
            .AddSingleton<LanguageRefresh>()
            .AddSingleton<TrayLifecycle>()
            .AddSingleton<InAppNotificationPresenter>();
    }

    private static IServiceCollection RegisterNotificationServices(this IServiceCollection services) =>
        services.AddSingleton<IDesktopNotifier, NotifySendNotifier>()
            .AddSingleton<INotificationPresenter>(provider => new DesktopNotificationPresenter(
                provider.GetRequiredService<InAppNotificationPresenter>(),
                provider.GetRequiredService<IDesktopNotifier>(),
                provider.GetRequiredService<IHostApplicationLifetime>(),
                provider.GetRequiredService<Func<INotificationService>>(),
                action => Dispatcher.UIThread.Post(action)))
            .AddSingleton<INotificationService>(provider => new NotificationService(
                provider.GetRequiredService<INotificationPresenter>(),
                target => provider.GetRequiredService<TrayLifecycle>().Open(target.Screen, target.TargetId),
                provider.GetRequiredService<ILocalisationService>(),
                TimeProvider.System,
                notificationAggregationWindow))
            .AddSingleton<DaemonNotificationBridge>()
            .AddSingleton<TrayConflictBadge>()
            .AddSingleton<TraySyncPause>();
}
