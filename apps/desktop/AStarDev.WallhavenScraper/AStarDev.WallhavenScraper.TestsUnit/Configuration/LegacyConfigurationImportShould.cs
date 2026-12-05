using System.Text.Json;
using AStarDev.FunctionalParadigm;
using AStarDev.WallhavenScraper.Configuration;

namespace AStarDev.WallhavenScraper.TestsUnit.Configuration;

public sealed class LegacyConfigurationImportShould
{
    [Fact]
    public void ImportCategoriesWithoutCredentials()
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "legacy-scrape-configuration.json"));

        var configuration = LegacyConfigurationImport.Parse(json).ShouldBeOfType<Ok<ScraperConfiguration, ScraperError>>().Value;

        configuration.SearchCategories.ShouldBe(
        [
            new SearchCategory(new WallhavenTagId(101), "Test Landscapes", 480, 12, 20, true),
            new SearchCategory(new WallhavenTagId(202), "Test Cities", 48, 2, 2, true)
        ]);
        configuration.Settings.ShouldBe(new ScraperSettings(
            "https://wallhaven.example.test/", "search?q=id:", "&categories=111&page=", "toplist?page=",
            "/test/pictures", "/test/pictures/save", "/test/pictures/wallhaven", "/test/pictures/famous", ApiKey.None));
        var everythingKept = JsonSerializer.Serialize(configuration) + configuration;
        everythingKept.ShouldNotContain("made-up-person@example.test");
        everythingKept.ShouldNotContain("made-up-username");
        everythingKept.ShouldNotContain("made-up-password");
        everythingKept.ShouldNotContain("dead-sub-directory");
    }

    [Fact]
    public void FailWhenTheScrapeConfigurationSectionIsMissing()
        => LegacyConfigurationImport.Parse("""{ "somethingElse": {} }""").ShouldBeOfType<Fail<ScraperConfiguration, ScraperError>>();

    [Fact]
    public void FailWhenTheFileIsNotJson()
        => LegacyConfigurationImport.Parse("not json").ShouldBeOfType<Fail<ScraperConfiguration, ScraperError>>();
}
