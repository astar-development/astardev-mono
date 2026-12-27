using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Wallpaper;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Wallpaper;

public sealed class DesktopBackgroundShould
{
    [Theory]
    [InlineData("GNOME", nameof(WallpaperDesktop.Gnome))]
    [InlineData("ubuntu:GNOME", nameof(WallpaperDesktop.Gnome))]
    [InlineData("GNOME-Classic:GNOME", nameof(WallpaperDesktop.Gnome))]
    [InlineData("gnome", nameof(WallpaperDesktop.Gnome))]
    [InlineData("X-Cinnamon", nameof(WallpaperDesktop.Cinnamon))]
    [InlineData("Cinnamon", nameof(WallpaperDesktop.Cinnamon))]
    [InlineData("KDE", nameof(WallpaperDesktop.Plasma))]
    [InlineData("kde", nameof(WallpaperDesktop.Plasma))]
    public void detect_gnome_cinnamon_and_plasma_from_xdg_current_desktop(string currentDesktop, string expected)
        => DesktopBackground.Detect(currentDesktop).ShouldBe(Option.Some(Enum.Parse<WallpaperDesktop>(expected)));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("XFCE")]
    [InlineData("LXQt")]
    public void detect_no_supported_desktop_otherwise(string? currentDesktop)
        => DesktopBackground.Detect(currentDesktop).ShouldBe(Option.None<WallpaperDesktop>());

    [Fact]
    public void set_the_light_and_dark_picture_on_gnome()
        => Flat(DesktopBackground.Commands(WallpaperDesktop.Gnome, [new ScreenWallpaper(0, "/home/ada/wall paper.jpg")])).ShouldBe(
        [
            "gsettings set org.gnome.desktop.background picture-uri file:///home/ada/wall%20paper.jpg",
            "gsettings set org.gnome.desktop.background picture-uri-dark file:///home/ada/wall%20paper.jpg"
        ]);

    [Fact]
    public void set_the_one_picture_on_cinnamon()
        => Flat(DesktopBackground.Commands(WallpaperDesktop.Cinnamon, [new ScreenWallpaper(0, "/home/ada/wall.jpg")])).ShouldBe(["gsettings set org.cinnamon.desktop.background picture-uri file:///home/ada/wall.jpg"]);

    [Fact]
    public void set_each_plasma_screen_its_own_picture_zoomed_to_cover_it_in_one_plasma_script()
    {
        var command = DesktopBackground.Commands(WallpaperDesktop.Plasma, [new ScreenWallpaper(0, "/home/ada/wide.jpg"), new ScreenWallpaper(1, "/home/ada/it's \"small\".jpg")]).ShouldHaveSingleItem();

        command.Program.ShouldBe("qdbus-qt6");
        command.Arguments.Take(3).ShouldBe(["org.kde.plasmashell", "/PlasmaShell", "org.kde.PlasmaShell.evaluateScript"]);
        command.Arguments[3].ShouldStartWith("var files = {\"0\":\"file:///home/ada/wide.jpg\",\"1\":\"file:///home/ada/it\\u0027s%20%22small%22.jpg\"}; ");
        command.Arguments[3].ShouldContain("d.writeConfig(\"Image\", file); d.writeConfig(\"FillMode\", 2);");
    }

    [Fact]
    public void read_each_plasma_screen_once_in_screen_order()
        => DesktopBackground.ParseScreens("[[1,1920,1080],[0,3440,1440],[0,3440,1440]]\n").ShouldBeOfType<Ok<IReadOnlyList<WallpaperScreen>, string>>().Value
            .ShouldBe([new WallpaperScreen(0, 3440, 1440), new WallpaperScreen(1, 1920, 1080)]);

    [Fact]
    public void say_why_plasmas_screens_could_not_be_read()
        => DesktopBackground.ParseScreens("not json").ShouldBeOfType<Fail<IReadOnlyList<WallpaperScreen>, string>>().Error.ShouldStartWith("Plasma's screens could not be read");

    private static string[] Flat(IReadOnlyList<DesktopCommand> commands) => [.. commands.Select(command => string.Join(' ', [command.Program, .. command.Arguments]))];
}
