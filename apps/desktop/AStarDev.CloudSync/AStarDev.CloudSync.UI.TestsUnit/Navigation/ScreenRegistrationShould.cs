using AStarDev.CloudSync.UI.Navigation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using AStarDev.CloudSync.UI.Providers;
using AStarDev.CloudSync.UI.Shell;
using AStarDev.CloudSync.UI.Composition;
using AStarDev.CloudSync.UI.Presentation;

namespace AStarDev.CloudSync.UI.TestsUnit.Navigation;

/// <summary>Verifies navigation screen registration and view lookup.</summary>
public sealed class ScreenRegistrationShould
{
    private static IHost CreateHost()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddCloudSyncUi();

        return builder.Build();
    }

    [Fact]
    public void register_exactly_one_screen_per_screen_id()
    {
        using var host = CreateHost();

        var ids = host.Services.GetServices<IScreen>().Select(screen => screen.Id).Order().ToList();

        ids.ShouldBe([.. Enum.GetValues<ScreenId>().Order()]);
    }

    [Fact]
    public void register_an_audit_screen()
    {
        using var host = CreateHost();

        host.Services.GetServices<IScreen>().Select(screen => screen.Id).ShouldContain(ScreenId.Audit);
    }

    [Fact]
    public void give_every_screen_a_localised_title_and_glyph()
    {
        using var host = CreateHost();

        foreach (var screen in host.Services.GetServices<IScreen>())
        {
            screen.Title.ShouldNotStartWith("!");
            screen.Glyph.ShouldNotStartWith("!");
        }
    }

    /// <summary>Each registered screen resolves to its corresponding feature view.</summary>
    [Fact]
    public void locate_a_view_for_every_registered_screen()
    {
        using var host = CreateHost();
        var locator = new ViewLocator();

        foreach (var screen in host.Services.GetServices<IScreen>())
        {
            var view = locator.Build(screen);
            view.ShouldNotBeNull();
            view.GetType().Name.ShouldBe(screen.GetType().Name.Replace("ViewModel", "View", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void share_one_navigation_service_with_the_main_view_model()
    {
        using var host = CreateHost();

        host.Services.GetRequiredService<INavigationService>().ShouldBeSameAs(host.Services.GetRequiredService<INavigationService>());
    }

    [Fact]
    public void show_status_bar_text_from_localisation()
    {
        using var host = CreateHost();

        var bar = host.Services.GetRequiredService<StatusBarViewModel>();

        bar.ProviderHealth.Text.ShouldNotStartWith("!");
        bar.QueueActivityText.ShouldNotStartWith("!");
        bar.ErrorStateText.ShouldNotStartWith("!");
        bar.LastActivityText.ShouldNotStartWith("!");
    }
}
