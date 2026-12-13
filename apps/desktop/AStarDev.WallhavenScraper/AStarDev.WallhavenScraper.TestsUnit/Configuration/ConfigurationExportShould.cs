using AStarDev.FunctionalParadigm;
using AStarDev.WallhavenScraper.Configuration;

namespace AStarDev.WallhavenScraper.TestsUnit.Configuration;

public sealed class ConfigurationExportShould
{
    private const string Key = "made-up-api-key";

    private static readonly ScraperConfiguration configuration = new(
        new ScraperSettings("https://wallhaven.example.test/", "search?q=id:", "&page=", "toplist?page=", "/root", "/save", "/base", "/famous", new ApiKey(Key)),
        [new SearchCategory(new WallhavenTagId(7), "Test Forests", 96, 3, 4, false)],
        ["Test People"],
        ["Test Person"]);

    [Fact]
    public void LeaveOutTheApiKeyByDefault()
    {
        var json = ConfigurationExport.ToJson(configuration);

        json.ShouldNotContain(Key);
        var reimported = LegacyConfigurationImport.Parse(json).ShouldBeOfType<Ok<LegacyConfigurationImportResult, ScraperError>>().Value.Configuration;
        reimported.Settings.ShouldBe(configuration.Settings with { ApiKey = ApiKey.None });
        reimported.SearchCategories.ShouldBe(configuration.SearchCategories);
        reimported.PersonCategories.ShouldBe(configuration.PersonCategories);
        reimported.FamousPeople.ShouldBe(configuration.FamousPeople);
    }

    [Fact]
    public void IncludeTheApiKeyWhenAskedTo()
    {
        var json = ConfigurationExport.ToJson(configuration, ApiKeyExport.Include);

        LegacyConfigurationImport.Parse(json).ShouldBeOfType<Ok<LegacyConfigurationImportResult, ScraperError>>().Value.Configuration.Settings.ApiKey.ShouldBe(new ApiKey(Key));
    }

    [Fact]
    public void NotIncludeTheTileSize()
    {
        // The tile size lives in the UI preferences file beside the database, never in the configuration.
        var json = ConfigurationExport.ToJson(configuration, ApiKeyExport.Include);

        json.ShouldNotContain("tile", Case.Insensitive);
        json.ShouldNotContain(nameof(AStarDev.WallhavenScraper.Application.UiPreferences.TileWidth), Case.Insensitive);
    }
}
