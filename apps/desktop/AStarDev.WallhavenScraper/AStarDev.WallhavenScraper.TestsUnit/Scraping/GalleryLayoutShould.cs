using AStarDev.WallhavenScraper.Scraping;

namespace AStarDev.WallhavenScraper.TestsUnit.Scraping;

public sealed class GalleryLayoutShould
{
    [Theory]
    [InlineData(240, 1600, 240)]
    [InlineData(600, 1600, 384)]
    [InlineData(600, 800, 184)]
    [InlineData(120, 400, 84)]
    public void ClampTheTileWidthToItsColumn(double sliderWidth, double galleryWidth, double expected)
        => GalleryLayout.TileWidth(sliderWidth, galleryWidth).ShouldBe(expected);

    [Fact]
    public void UseTheSliderWidthBeforeTheGalleryIsLaidOut()
        => GalleryLayout.TileWidth(300, 0).ShouldBe(300);

    [Fact]
    public void NeverGoBelowZeroInATinyWindow()
        => GalleryLayout.TileWidth(300, 40).ShouldBe(0);
}
