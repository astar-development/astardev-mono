using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Composition;
using AStarDev.CloudSync.Presentation.Exports;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.Web.Exports;
using AStarDev.CloudSync.Web.Navigation;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Web.TestsUnit.Components;

/// <summary>A bUnit context with the shared presentation graph composed as the web app composes it, over a fake daemon client, with work posted inline.</summary>
public abstract class WebComponentContext : BunitContext
{
    protected WebComponentContext()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<Func<IIpcClient>>(() => new FakeIpcClient([], available: false));
        Services.AddCloudSyncPresentation(ServiceLifetime.Scoped, _ => action => action());
        Services.AddScoped<IExportSink, BrowserDownloadExportSink>();
        Services.AddScoped<INavigationService, WebNavigationService>();
        Services.AddScoped<Func<INavigationService>>(provider => provider.GetRequiredService<INavigationService>);
    }

    /// <summary>Switches the circuit's language.</summary>
    /// <param name="language">A language with resource files, such as <c>es-ES</c>.</param>
    protected void UseLanguage(string language) => Services.GetRequiredService<ILocalisationService>().Use(language);
}
