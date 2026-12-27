using AStarDev.PhotoAndFileManager.Cleanup;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Cleanup;

public sealed class ScreenshotRulesShould
{
    [Theory]
    [InlineData("Pictures/Screenshot_20260101-101010_Chrome.png")]
    [InlineData("Desktop/Screen Shot 2026-01-01 at 10.10.10.png")]
    [InlineData("Imágenes/Captura de pantalla 2026-01-01 101010.png")]
    [InlineData("Bilder/Bildschirmfoto vom 2026-01-01.jpg")]
    [InlineData("Pictures/screenshot.jpg")]
    public void find_a_screenshot_by_its_name(string path) => ScreenshotRules.Match(path, 4000, 3000, "Canon", false).ShouldBe(ScreenshotRule.Name);

    [Theory]
    [InlineData("Pictures/Screenshots/IMG_0001.jpg")]
    [InlineData("DCIM/Screen Shots/a.jpg")]
    [InlineData("Imágenes/Capturas de pantalla/b.jpg")]
    public void find_a_screenshot_by_its_folder(string path) => ScreenshotRules.Match(path, 4000, 3000, null, false).ShouldBe(ScreenshotRule.Folder);

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1170, 2532)]
    [InlineData(2532, 1170)]
    public void find_a_png_with_no_camera_at_a_screen_size(int width, int height) => ScreenshotRules.Match("Pictures/IMG_0001.png", width, height, null, false).ShouldBe(ScreenshotRule.ScreenSize);

    [Fact]
    public void not_take_a_camera_png_an_odd_size_or_a_jpeg_at_a_screen_size_for_a_screenshot()
    {
        ScreenshotRules.Match("Pictures/IMG_0001.png", 1920, 1080, "Apple", false).ShouldBeNull();
        ScreenshotRules.Match("Pictures/IMG_0001.png", 1921, 1080, null, false).ShouldBeNull();
        ScreenshotRules.Match("Pictures/IMG_0001.jpg", 1920, 1080, null, false).ShouldBeNull();
        ScreenshotRules.Match("Pictures/IMG_0001.png", null, null, null, false).ShouldBeNull();
    }

    [Fact]
    public void find_a_screenshot_the_ai_tagger_tagged() => ScreenshotRules.Match("Pictures/IMG_0001.jpg", 4032, 3024, null, true).ShouldBe(ScreenshotRule.AiTag);

    [Fact]
    public void not_take_a_phone_photo_for_a_screenshot()
        => ScreenshotRules.Match("Pictures/Camera Roll/2026/IMG_20260101_101010.jpg", 4032, 3024, "samsung", false).ShouldBeNull();

    [Fact]
    public void prefer_the_name_rule_over_the_others()
        => ScreenshotRules.Match("Screenshots/Screenshot_1.png", 1920, 1080, null, true).ShouldBe(ScreenshotRule.Name);
}
