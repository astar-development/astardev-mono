using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.CloudSync.Web.Components.Layout;

namespace AStarDev.CloudSync.Web.TestsUnit.Components;

public sealed class NavMenuShould : WebComponentContext
{
    [Fact]
    public void link_every_rail_screen_in_order_under_its_title()
    {
        var menu = Render<NavMenu>();

        var links = menu.FindAll("a.rail-link");
        links.Select(link => link.GetAttribute("href")).ShouldBe(ScreenIds.Primary.Select(screen => screen.ToString().ToLowerInvariant()));
        links[0].GetAttribute("title").ShouldBe("Dashboard");
    }

    [Fact]
    public void name_the_screens_in_the_chosen_language()
    {
        UseLanguage("es-ES");

        var menu = Render<NavMenu>();

        menu.Find("nav").GetAttribute("aria-label").ShouldBe("Pantallas");
    }
}
