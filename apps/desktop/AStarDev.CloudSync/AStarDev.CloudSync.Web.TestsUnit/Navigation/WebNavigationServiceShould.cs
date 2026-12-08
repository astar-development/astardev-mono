using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.CloudSync.Web.Navigation;
using AStarDev.FunctionalParadigm;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Web.TestsUnit.Navigation;

public sealed class WebNavigationServiceShould : BunitContext
{
    private readonly RecordingScreen dashboard = new(ScreenId.Dashboard);
    private readonly RecordingScreen conflicts = new(ScreenId.Conflicts);

    private NavigationManager Browser => Services.GetRequiredService<NavigationManager>();

    private WebNavigationService Create() => new([dashboard, conflicts], Browser);

    [Fact]
    public void change_the_address_and_tell_the_screen_its_target()
    {
        var service = Create();
        var raised = false;
        service.Navigated += (_, _) => raised = true;

        service.Navigate(ScreenId.Conflicts, "c-1").ShouldBeOfType<Ok<Unit, NavigationError>>();

        Browser.ToBaseRelativePath(Browser.Uri).ShouldBe("conflicts?target=c-1");
        conflicts.Targets.ShouldBe(["c-1"]);
        service.CurrentTargetId.ShouldBe("c-1");
        service.Current.ShouldBeSameAs(conflicts);
        raised.ShouldBeTrue();
    }

    [Fact]
    public void refuse_a_screen_that_is_not_registered_and_stay_put()
    {
        var service = Create();

        var result = service.Navigate(ScreenId.Search);

        result.ShouldBeOfType<Fail<Unit, NavigationError>>().Error.Value.ShouldBeOfType<ScreenNotRegistered>().Screen.ShouldBe(ScreenId.Search);
        Browser.ToBaseRelativePath(Browser.Uri).ShouldBe(string.Empty);
    }

    [Fact]
    public void show_the_dashboard_for_an_address_that_is_no_screen() => Create().Current.ShouldBeSameAs(dashboard);

    [Fact]
    public void follow_the_address_the_user_went_to()
    {
        var service = Create();

        Browser.NavigateTo("conflicts");

        service.Current.ShouldBeSameAs(conflicts);
    }

    private sealed class RecordingScreen(ScreenId id) : IScreen
    {
        public List<string?> Targets { get; } = [];

        public ScreenId Id => id;

        public string Title => id.ToString();

        public string Glyph => "*";

        public void OnNavigatedTo(string? targetId) => Targets.Add(targetId);
    }
}
