using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Database;
using AStarDev.WallhavenScraper.Scraping;

namespace AStarDev.WallhavenScraper.TestsUnit.Scraping;

public sealed class TagFlagRulesShould
{
    [Fact]
    public void MakeANewUpperCasePersonTagFamousUnlessAStoredFlagSaysOtherwise()
    {
        WallhavenTag[] tags = [new(1, "Jane Doe", "Models"), new(2, "finger pointing", "Models"), new(3, "Beach", "Nature"), new(4, "John Roe", "Models")];
        var stored = new Dictionary<WallhavenTagId, TagFlag> { [new WallhavenTagId(4)] = new(new WallhavenTagId(4), "Old Name", "Models", false, true, false) };

        var flags = TagFlagRules.Resolve(tags, stored, PersonCategoryDefaults.Names);

        flags.Select(flag => flag.Famous).ShouldBe([true, false, false, false]);
        flags[3].ShouldBe(new TagFlag(new WallhavenTagId(4), "John Roe", "Models", false, true, false));
    }
}
