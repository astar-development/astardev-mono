using AStarDev.CloudSync.Presentation.Theming;
using AStarDev.CloudSync.Web.Theming;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Web.TestsUnit.Theming;

public sealed class CssThemeServiceShould
{
    [Fact]
    public void start_dark() => new CssThemeService().CssClass.ShouldBe("theme-dark");

    [Fact]
    public void name_the_class_of_a_known_theme_whatever_its_case_and_say_it_changed()
    {
        var service = new CssThemeService();
        var changed = false;
        service.Changed += (_, _) => changed = true;

        service.Apply("purpleunicorn").ShouldBeOfType<Ok<Unit, ThemeError>>();

        service.Current.ShouldBe("PurpleUnicorn");
        service.CssClass.ShouldBe("theme-purpleunicorn");
        changed.ShouldBeTrue();
    }

    [Fact]
    public void follow_the_browsers_light_or_dark_preference_with_the_system_theme()
    {
        var service = new CssThemeService();

        service.Apply("System").ShouldBeOfType<Ok<Unit, ThemeError>>();

        service.CssClass.ShouldBe("theme-system");
    }

    [Fact]
    public void refuse_an_unknown_theme_and_keep_the_current_one()
    {
        var service = new CssThemeService();
        service.Apply("Light");

        service.Apply("Neon").ShouldBeOfType<Fail<Unit, ThemeError>>().Error.Value.ShouldBeOfType<UnknownTheme>().Theme.ShouldBe("Neon");

        service.Current.ShouldBe("Light");
    }
}
