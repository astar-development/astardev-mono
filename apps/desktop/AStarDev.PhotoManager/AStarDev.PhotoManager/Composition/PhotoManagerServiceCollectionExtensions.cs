using System.Globalization;
using AStarDev.CloudSync.IPC;
using AStarDev.PhotoManager.Application;
using AStarDev.PhotoManager.Daemon;
using AStarDev.PhotoManager.Dashboard;
using AStarDev.PhotoManager.Localisation;
using Avalonia.Threading;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.PhotoManager.Composition;

/// <summary>The photo manager's service graph in one place, so the application and the tests compose the same services.</summary>
internal static class PhotoManagerServiceCollectionExtensions
{
    /// <summary>The <c>service.name</c> the photo manager's telemetry is reported under.</summary>
    public const string ServiceName = "astardev-photo-manager";

    /// <summary>
    /// Registers the localised texts for the current UI culture, the CloudSync link over the Daemon's IPC socket (<c>Ipc:SocketPath</c>, else the CloudSync UI's default)
    /// the statistics dashboard and the main window's view model. The photo manager has no database of its own and never opens CloudSync's.
    /// </summary>
    /// <example>
    /// <code>
    /// builder.Services.AddPhotoManager();
    /// </code>
    /// </example>
    public static IServiceCollection AddPhotoManager(this IServiceCollection services) =>
        services
            .AddSingleton(_ => LocalisationService.Load(typeof(PhotoManagerServiceCollectionExtensions).Assembly, CultureInfo.CurrentUICulture.Name))
            .AddSingleton(TimeProvider.System)
            .AddSingleton<Func<IIpcClient>>(provider =>
            {
                var socketPath = DaemonConnection.SocketPath(provider.GetRequiredService<IConfiguration>(), Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR"));

                return () => UnixSocketIpc.CreateClient(socketPath);
            })
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<DaemonLinkViewModel>(provider, (Action<Action>)(action => Dispatcher.UIThread.Post(action))))
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<DashboardViewModel>(provider, CultureInfo.CurrentCulture, (Action<Action>)(action => Dispatcher.UIThread.Post(action))))
            .AddSingleton<MainWindowViewModel>();
}
