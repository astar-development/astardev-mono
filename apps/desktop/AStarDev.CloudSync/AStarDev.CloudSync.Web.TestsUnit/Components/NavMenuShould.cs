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
    public void show_the_decorative_logo_before_the_title_in_the_home_link()
    {
        var menu = Render<NavMenu>();

        var brand = menu.Find("a.brand");
        brand.GetAttribute("href").ShouldBe(string.Empty);
        var logo = brand.FirstElementChild.ShouldNotBeNull();
        logo.TagName.ShouldBe("IMG");
        logo.GetAttribute("src").ShouldBe("astar-logo.ico");
        logo.GetAttribute("alt").ShouldBe(string.Empty);
        brand.TextContent.Trim().ShouldBe("CloudSync");
    }

    [Fact]
    public void name_the_screens_in_the_chosen_language()
    {
        UseLanguage("es-ES");

        var menu = Render<NavMenu>();

        menu.Find("nav").GetAttribute("aria-label").ShouldBe("Pantallas");
    }
}
