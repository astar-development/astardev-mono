using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.CloudSync.Web.Navigation;

namespace AStarDev.CloudSync.Web.TestsUnit.Navigation;

public sealed class ScreenRoutesShould
{
    [Theory]
    [InlineData(ScreenId.Dashboard, "/dashboard")]
    [InlineData(ScreenId.Diagnostics, "/diagnostics")]
    public void give_each_screen_a_kebab_case_route(ScreenId screen, string route) => ScreenRoutes.RouteOf(screen).ShouldBe(route);

    [Fact]
    public void carry_the_target_as_an_escaped_query_value() => ScreenRoutes.RouteOf(ScreenId.Conflicts, "a b/c").ShouldBe("/conflicts?target=a%20b%2Fc");

    [Fact]
    public void ignore_a_blank_target() => ScreenRoutes.RouteOf(ScreenId.Queue, " ").ShouldBe("/queue");

    [Theory]
    [InlineData("conflicts", ScreenId.Conflicts)]
    [InlineData("Conflicts/", ScreenId.Conflicts)]
    [InlineData("conflicts?target=1", ScreenId.Conflicts)]
    public void find_the_screen_of_a_path(string path, ScreenId screen) => ScreenRoutes.ScreenOf(path).ShouldBe(screen);

    [Theory]
    [InlineData("")]
    [InlineData("not-a-screen")]
    [InlineData("classifications")]
    [InlineData("search")]
    public void find_no_screen_for_another_path(string path) => ScreenRoutes.ScreenOf(path).ShouldBeNull();

    [Fact]
    public void give_every_screen_a_distinct_route() => Enum.GetValues<ScreenId>().Select(screen => ScreenRoutes.RouteOf(screen)).ShouldBeUnique();
}
