using AStarDev.PhotoManager.Application;
using AStarDev.PhotoManager.Daemon;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.PhotoManager.TestsUnit.Composition;

public sealed class PhotoManagerCompositionShould
{
    [Fact]
    public void resolve_the_main_window_view_model_with_its_daemon_link_and_dashboard()
    {
        using var host = App.CreateHost();

        var main = host.Services.GetRequiredService<MainWindowViewModel>();

        main.Daemon.ShouldBeSameAs(host.Services.GetRequiredService<DaemonLinkViewModel>());
        main.Dashboard.ShouldBeSameAs(host.Services.GetRequiredService<AStarDev.PhotoManager.Dashboard.DashboardViewModel>());
    }
}
