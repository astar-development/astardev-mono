using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Database;
using AStarDev.WallhavenScraper.Scraping;

namespace AStarDev.WallhavenScraper.TestsUnit.Scraping;

public sealed class TagFlagRulesShould
{
    private static readonly string[] famousPeople = ["Jane Doe", "Giselle (Aespa)"];

    [Fact]
    public void MakeANewUpperCasePersonTagANameAndOnlyAListedOneFamousUnlessAStoredFlagSaysOtherwise()
    {
        WallhavenTag[] tags =
        [
            new(1, "Jane Doe", "Models"), new(2, "finger pointing", "Models"), new(3, "Beach", "Nature"), new(4, "John Roe", "Models"),
            new(5, "Unknown Model", "Models"), new(6, "Giselle (AESPA)", "Musicians"), new(7, "jane doe", "Models")
        ];
        var stored = new Dictionary<WallhavenTagId, TagFlag> { [new WallhavenTagId(4)] = new(new WallhavenTagId(4), "Old Name", "Models", false, true, false) };

        var flags = TagFlagRules.Resolve(tags, stored, PersonCategoryDefaults.Names, famousPeople);

        flags.Select(flag => flag.IsName).ShouldBe([true, false, false, true, true, true, false]);
        flags.Select(flag => flag.Famous).ShouldBe([true, false, false, false, false, true, false]);
        flags[3].ShouldBe(new TagFlag(new WallhavenTagId(4), "John Roe", "Models", false, true, false));
    }
}
