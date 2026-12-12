using AStarDev.FunctionalParadigm;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace AStarDev.Desktop.Theming.TestsUnit;

public sealed class ThemeSwitcherShould
{
    private static readonly Lazy<HeadlessUnitTestSession> Session = new(() => HeadlessUnitTestSession.StartNew(typeof(ThemeSwitcherShould)));

    private static readonly ThemeCatalogue Catalogue = new(
        new Uri("avares://AStarDev.Desktop.Theming.TestsUnit/Themes/"), ["Colours"], ["Icons"],
        [new("Light", "Light", ThemeVariant.Light), new("Dark", "Dark", ThemeVariant.Dark)]);

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<TestApp>().UseHeadless(new AvaloniaHeadlessPlatformOptions());

    [Fact]
    public void offer_system_before_the_apps_own_themes() => new ThemeSwitcher(Catalogue).Available.ShouldBe(["System", "Light", "Dark"]);

    [Fact]
    public void list_each_themes_own_files_then_the_shared_ones()
        => Catalogue.FilesOf(Catalogue.Themes[1]).ShouldBe(["Dark/Colours", "Shared/Icons"]);

    [Fact]
    public Task merge_a_themes_dictionaries_and_set_its_variant_replacing_the_previous_theme()
        => RunAsync(application =>
        {
            var themes = new ThemeSwitcher(Catalogue);

            themes.Apply("Light").ShouldBeOfType<Ok<Unit, ThemeSwitchError>>();
            themes.Apply("Dark").ShouldBeOfType<Ok<Unit, ThemeSwitchError>>();

            (themes.Current, application.RequestedThemeVariant).ShouldBe(("Dark", ThemeVariant.Dark));
            application.Resources.MergedDictionaries.Count.ShouldBe(2);
            Surface(application).ShouldBe(Colors.Black);
            application.TryGetResource("Test.Icon", null, out var icon).ShouldBeTrue();
            icon.ShouldBe("icon");
        });

    [Fact]
    public Task follow_the_desktop_with_the_system_theme()
        => RunAsync(application =>
        {
            var themes = new ThemeSwitcher(Catalogue);

            themes.Apply("System").ShouldBeOfType<Ok<Unit, ThemeSwitchError>>();

            (themes.Current, application.RequestedThemeVariant).ShouldBe(("System", ThemeVariant.Default));
            Surface(application).ShouldBe(application.ActualThemeVariant == ThemeVariant.Dark ? Colors.Black : Colors.White);
        });

    [Fact]
    public Task refuse_a_theme_the_app_does_not_offer_and_keep_the_current_one()
        => RunAsync(application =>
        {
            var themes = new ThemeSwitcher(Catalogue);
            _ = themes.Apply("Dark");

            themes.Apply("Hacker").ShouldBe(new Fail<Unit, ThemeSwitchError>(new ThemeSwitchUnknownTheme("Hacker")));

            (themes.Current, application.RequestedThemeVariant).ShouldBe(("Dark", ThemeVariant.Dark));
            Surface(application).ShouldBe(Colors.Black);
        });

    [Fact]
    public Task only_set_the_variant_when_the_app_has_no_dictionaries()
        => RunAsync(application =>
        {
            var themes = new ThemeSwitcher(ThemeCatalogue.LightAndDark);

            _ = themes.Apply("Light");

            (application.RequestedThemeVariant, application.Resources.MergedDictionaries.Count).ShouldBe((ThemeVariant.Light, 0));
        });

    [Fact]
    public void fail_when_no_application_is_running()
        => new ThemeSwitcher(Catalogue).Apply("Dark").ShouldBe(new Fail<Unit, ThemeSwitchError>(new ThemeSwitchNoApplication()));

    private static Color Surface(Avalonia.Application application) => application.TryGetResource("Test.Surface", null, out var colour) ? (Color)colour! : default;

    private static Task RunAsync(Action<Avalonia.Application> test)
        => Session.Value.Dispatch(() =>
        {
            var application = Avalonia.Application.Current!;
            application.Resources.MergedDictionaries.Clear();
            test(application);
        }, TestContext.Current.CancellationToken);

    private sealed class TestApp : Avalonia.Application
    {
        public override void Initialize() => Styles.Add(new FluentTheme());
    }
}
