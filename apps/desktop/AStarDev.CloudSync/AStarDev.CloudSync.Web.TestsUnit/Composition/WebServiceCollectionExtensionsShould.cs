using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Exports;
using AStarDev.CloudSync.Presentation.Home;
using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.CloudSync.Presentation.Notifications;
using AStarDev.CloudSync.Presentation.Platform;
using AStarDev.CloudSync.Presentation.Settings;
using AStarDev.CloudSync.Presentation.Theming;
using AStarDev.CloudSync.Web.Composition;
using AStarDev.CloudSync.Web.Hosting;
using AStarDev.CloudSync.Web.Platform;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Web.TestsUnit.Composition;

public sealed class WebServiceCollectionExtensionsShould
{
    private static WebApplication Build()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddCloudSyncWeb();

        return builder.Build();
    }

    [Fact]
    public async Task give_each_browser_tab_its_own_connection()
    {
        await using var app = Build();
        await using var first = app.Services.CreateAsyncScope();
        await using var second = app.Services.CreateAsyncScope();

        first.ServiceProvider.GetRequiredService<ConnectionViewModel>().ShouldNotBeSameAs(second.ServiceProvider.GetRequiredService<ConnectionViewModel>());
        first.ServiceProvider.GetServices<CircuitHandler>().OfType<ConnectionCircuitHandler>().ShouldHaveSingleItem();
    }

    [Fact]
    public async Task supply_every_platform_contract_the_shared_view_models_need()
    {
        await using var app = Build();
        await using var scope = app.Services.CreateAsyncScope();

        scope.ServiceProvider.GetRequiredService<IUriLauncher>().ShouldNotBeNull();
        scope.ServiceProvider.GetRequiredService<IExportSink>().ShouldNotBeNull();
        scope.ServiceProvider.GetRequiredService<IFilePicker>().ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<BrowserFilePicker>());
        scope.ServiceProvider.GetRequiredService<IThemeService>().ShouldNotBeNull();
        scope.ServiceProvider.GetRequiredService<INotificationService>().ShouldNotBeNull();
        scope.ServiceProvider.GetRequiredService<Func<INavigationService>>().ShouldNotBeNull();
        scope.ServiceProvider.GetRequiredService<ExportCommand>().ShouldNotBeNull();
        scope.ServiceProvider.GetRequiredService<IFolderPicker>().ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<ServerFolderPicker>());
        scope.ServiceProvider.GetServices<IScreen>().Select(screen => screen.Id).ShouldContain(ScreenId.Providers);
        scope.ServiceProvider.GetServices<IScreen>().Select(screen => screen.Id).ShouldContain(ScreenId.Settings);
        scope.ServiceProvider.GetRequiredService<RefreshCoordinator>().ShouldNotBeNull();
        scope.ServiceProvider.GetRequiredService<SettingsStartup>().ShouldNotBeNull();
    }
}
