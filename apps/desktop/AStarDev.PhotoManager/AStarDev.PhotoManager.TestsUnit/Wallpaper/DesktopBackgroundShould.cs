using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.Wallpaper;

namespace AStarDev.PhotoManager.TestsUnit.Wallpaper;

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
        => Flat(DesktopBackground.Commands(WallpaperDesktop.Gnome, "/home/ada/wall paper.jpg")).ShouldBe(
        [
            "gsettings set org.gnome.desktop.background picture-uri file:///home/ada/wall%20paper.jpg",
            "gsettings set org.gnome.desktop.background picture-uri-dark file:///home/ada/wall%20paper.jpg"
        ]);

    [Fact]
    public void set_the_one_picture_on_cinnamon()
        => Flat(DesktopBackground.Commands(WallpaperDesktop.Cinnamon, "/home/ada/wall.jpg")).ShouldBe(["gsettings set org.cinnamon.desktop.background picture-uri file:///home/ada/wall.jpg"]);

    [Fact]
    public void set_the_picture_on_every_plasma_screen_zoomed_to_cover_it()
        => DesktopBackground.Commands(WallpaperDesktop.Plasma, "/home/ada/wall paper.jpg").ShouldHaveSingleItem()
            .ShouldSatisfyAllConditions(
                command => command.Program.ShouldBe("plasma-apply-wallpaperimage"),
                command => command.Arguments.ShouldBe(["--fill-mode", "preserveAspectCrop", "/home/ada/wall paper.jpg"]));

    private static string[] Flat(IReadOnlyList<DesktopCommand> commands) => [.. commands.Select(command => string.Join(' ', [command.Program, .. command.Arguments]))];
}
