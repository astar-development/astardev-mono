using AStarDev.FunctionalParadigm;
using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Database;
using AStarDev.WallhavenScraper.Scraping;

namespace AStarDev.WallhavenScraper.TestsUnit.Scraping;

public sealed class SaveLocationShould
{
    private static readonly ScraperSettings settings = ScraperConfiguration.Empty.Settings with { BaseDirectory = "/test/base", BaseDirectoryFamous = "/test/famous" };

    [Fact]
    public void UseFamousRootNameAndCategorySegments()
    {
        TagFlag[] tags = [new(new WallhavenTagId(1), "Jane Doe", "Models", false, false, true), new(new WallhavenTagId(2), "beach", "Nature", false, false, false)];

        SaveLocation.For(settings, "Hot Wallpapers", new WallpaperId("abc123"), ".jpg", tags)
            .ShouldBeOfType<Ok<string, ScraperError>>().Value.ShouldBe(Path.Combine("/test/famous", "jane-doe", "hot-wallpapers", "Jane_Doe_abc123.jpg"));
        SaveLocation.For(settings, "Hot Wallpapers", new WallpaperId("abc123"), ".jpg", [tags[1]])
            .ShouldBeOfType<Ok<string, ScraperError>>().Value.ShouldBe(Path.Combine("/test/base", "hot-wallpapers", "abc123.jpg"));
    }

    [Theory]
    [InlineData("../../etc/passwd", "Hot Wallpapers", "/test/base")]
    [InlineData("abc123", "..", "/test/base")]
    [InlineData("abc123", "Hot Wallpapers", "")]
    public void RefuseAPathOutsideTheSaveRoot(string wallpaperId, string categoryName, string baseDirectory)
        => SaveLocation.For(settings with { BaseDirectory = baseDirectory }, categoryName, new WallpaperId(wallpaperId), ".jpg", [])
            .ShouldBeOfType<Fail<string, ScraperError>>();
}
