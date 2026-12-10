using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Composition;
using AStarDev.CloudSync.Presentation.Exports;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.CloudSync.Presentation.Platform;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.Web.Platform;
using AStarDev.CloudSync.Web.Exports;
using AStarDev.CloudSync.Web.Navigation;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Web.TestsUnit.Components;

/// <summary>A bUnit context with the shared presentation graph composed as the web app composes it, over a fake daemon client, with work posted inline.</summary>
public abstract class WebComponentContext : BunitContext
{
    private IIpcClient? client;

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
    }

    /// <summary>Switches the circuit's language.</summary>
    /// <param name="language">A language with resource files, such as <c>es-ES</c>.</param>
    protected void UseLanguage(string language) => Services.GetRequiredService<ILocalisationService>().Use(language);

    /// <summary>Uses the supplied client for screens rendered by this context.</summary>
    /// <param name="client">The fake daemon client.</param>
    protected void UseClient(IIpcClient client) => this.client = client;
}
