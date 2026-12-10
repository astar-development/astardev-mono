using AStarDev.CloudSync.Observability;
using AStarDev.CloudSync.Presentation.Composition;
using AStarDev.CloudSync.Presentation.Exports;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.CloudSync.Presentation.Notifications;
using AStarDev.CloudSync.Presentation.Platform;
using AStarDev.CloudSync.Presentation.Theming;
using AStarDev.CloudSync.Web.Exports;
using AStarDev.CloudSync.Web.Hosting;
using AStarDev.CloudSync.Web.Navigation;
using AStarDev.CloudSync.Web.Notifications;
using AStarDev.CloudSync.Web.Platform;
using AStarDev.CloudSync.Web.Theming;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace AStarDev.CloudSync.Web.Composition;

/// <summary>The web UI's whole service graph in one place, so the application and the tests compose exactly the same services.</summary>
internal static class WebServiceCollectionExtensions
{
    private const string ServiceName = "astardev-cloudsync-web";

    private static readonly TimeSpan notificationAggregationWindow = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Registers the shared presentation graph once per circuit, so each browser tab owns one daemon connection, as one Avalonia UI instance does,
    /// plus the web's own dispatcher, navigation and platform adapters, and telemetry under the <c>OpenTelemetry:OtlpEndpoint</c> setting.
    /// </summary>
    /// <param name="services">The collection to add to.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddCloudSyncWeb(this IServiceCollection services)
    {
        services.AddRazorComponents().AddInteractiveServerComponents();

        return services.AddCloudSyncTelemetry(ServiceName)
            .AddScoped<CircuitDispatcher>()
            .AddCloudSyncPresentation(ServiceLifetime.Scoped, provider => provider.GetRequiredService<CircuitDispatcher>().Post)
            .AddScoped<CircuitHandler, ConnectionCircuitHandler>()
            .AddScoped<INavigationService, WebNavigationService>()
            .AddScoped<Func<INavigationService>>(provider => provider.GetRequiredService<INavigationService>)
            .AddScoped<IUriLauncher, BrowserUriLauncher>()
            .AddScoped<BrowserFilePicker>()
            .AddScoped<IFilePicker>(provider => provider.GetRequiredService<BrowserFilePicker>())
            .AddScoped<IExportSink, BrowserDownloadExportSink>()
            .AddScoped(_ => new ServerFolderPicker(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)))
            .AddScoped<IFolderPicker>(provider => provider.GetRequiredService<ServerFolderPicker>())
            .AddScoped<CssThemeService>()
            .AddScoped<IThemeService>(provider => provider.GetRequiredService<CssThemeService>())
            .AddScoped<InPageNotificationPresenter>()
            .AddScoped<INotificationService>(provider => new NotificationService(
                provider.GetRequiredService<InPageNotificationPresenter>(),
                target => provider.GetRequiredService<INavigationService>().Navigate(target.Screen, target.TargetId),
                provider.GetRequiredService<ILocalisationService>(),
                provider.GetRequiredService<TimeProvider>(),
                notificationAggregationWindow))
            .AddScoped<Func<INotificationService>>(provider => provider.GetRequiredService<INotificationService>);
    }
}
