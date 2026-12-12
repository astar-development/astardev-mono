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
    public void detect_gnome_and_cinnamon_from_xdg_current_desktop(string currentDesktop, string expected)
        => DesktopBackground.Detect(currentDesktop).ShouldBe(Option.Some(Enum.Parse<WallpaperDesktop>(expected)));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("KDE")]
    [InlineData("XFCE")]
    [InlineData("LXQt")]
    public void detect_no_supported_desktop_otherwise(string? currentDesktop)
        => DesktopBackground.Detect(currentDesktop).ShouldBe(Option.None<WallpaperDesktop>());

    [Fact]
    public void set_the_light_and_dark_picture_on_gnome()
        => DesktopBackground.GsettingsArguments(WallpaperDesktop.Gnome, "file:///home/ada/wall%20paper.jpg").ShouldBe(
        [
            ["set", "org.gnome.desktop.background", "picture-uri", "file:///home/ada/wall%20paper.jpg"],
            ["set", "org.gnome.desktop.background", "picture-uri-dark", "file:///home/ada/wall%20paper.jpg"]
        ]);

    [Fact]
    public void set_the_one_picture_on_cinnamon()
        => DesktopBackground.GsettingsArguments(WallpaperDesktop.Cinnamon, "file:///home/ada/wall.jpg").ShouldBe(
        [
            ["set", "org.cinnamon.desktop.background", "picture-uri", "file:///home/ada/wall.jpg"]
        ]);
}
