using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Composition;
using AStarDev.CloudSync.Presentation.Exports;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.CloudSync.Presentation.Notifications;
using AStarDev.CloudSync.Presentation.Platform;
using AStarDev.CloudSync.Presentation.Theming;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.Web.Platform;
using AStarDev.CloudSync.Web.Exports;
using AStarDev.CloudSync.Web.Navigation;
using AStarDev.CloudSync.Web.Notifications;
using AStarDev.CloudSync.Web.Theming;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Web.TestsUnit.Components;

/// <summary>A bUnit context with the shared presentation graph composed as the web app composes it, over a fake daemon client, with work posted inline.</summary>
public abstract class WebComponentContext : BunitContext
{
    private IIpcClient? client;
    private string folderPickerStart = Path.GetTempPath();

    protected WebComponentContext(IIpcClient? client = null)
    {
        this.client = client;
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<Func<IIpcClient>>(() => this.client ?? new FakeIpcClient([], available: false));
        Services.AddCloudSyncPresentation(ServiceLifetime.Scoped, _ => action => action());
        Services.AddScoped<IExportSink, BrowserDownloadExportSink>();
        Services.AddScoped<IUriLauncher, BrowserUriLauncher>();
        Services.AddScoped<BrowserFilePicker>();
        Services.AddScoped<IFilePicker>(provider => provider.GetRequiredService<BrowserFilePicker>());
        Services.AddScoped<INavigationService, WebNavigationService>();
        Services.AddScoped<Func<INavigationService>>(provider => provider.GetRequiredService<INavigationService>);
        Services.AddScoped(_ => new ServerFolderPicker(folderPickerStart));
        Services.AddScoped<IFolderPicker>(provider => provider.GetRequiredService<ServerFolderPicker>());
        Services.AddScoped<CssThemeService>();
        Services.AddScoped<IThemeService>(provider => provider.GetRequiredService<CssThemeService>());
        Services.AddScoped<InPageNotificationPresenter>();
        Services.AddScoped<INotificationService>(provider => new NotificationService(
            provider.GetRequiredService<InPageNotificationPresenter>(),
            _ => new Ok<Unit, NavigationError>(Unit.Instance),
            provider.GetRequiredService<ILocalisationService>(),
            provider.GetRequiredService<TimeProvider>(),
            TimeSpan.FromMinutes(5)));
        Services.AddScoped<Func<INotificationService>>(provider => provider.GetRequiredService<INotificationService>);
    }

    /// <summary>Starts the server folder picker in <paramref name="folder"/> instead of the temporary folder.</summary>
    /// <param name="folder">An existing folder.</param>
    protected void UseFolderPickerStart(string folder) => folderPickerStart = folder;

    /// <summary>Switches the circuit's language.</summary>
    /// <param name="language">A language with resource files, such as <c>es-ES</c>.</param>
    protected void UseLanguage(string language) => Services.GetRequiredService<ILocalisationService>().Use(language);

    /// <summary>Uses the supplied client for screens rendered by this context.</summary>
    /// <param name="client">The fake daemon client.</param>
    protected void UseClient(IIpcClient client) => this.client = client;
}
