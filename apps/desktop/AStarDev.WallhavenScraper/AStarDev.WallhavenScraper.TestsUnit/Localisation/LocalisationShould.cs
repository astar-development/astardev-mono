using System.Reflection;
using AStarDev.WallhavenScraper.Localisation;

namespace AStarDev.WallhavenScraper.TestsUnit.Localisation;

public sealed class LocalisationShould
{
    private static readonly Assembly scraper = typeof(LocalisationService).Assembly;

    [Fact]
    public void HaveTheSameKeysInEveryLanguage()
    {
        var catalogues = LocalisationCatalogue.LoadAll(scraper);

        catalogues.Keys.ShouldBe(["en-GB", "es-ES"], ignoreOrder: true);
        catalogues["es-ES"].Keys.Order().ShouldBe(catalogues["en-GB"].Keys.Order());
    }

    [Fact]
    public void HaveATextForEveryKeyInCode()
    {
        var english = LocalisationCatalogue.LoadAll(scraper)["en-GB"];
        var keys = scraper.GetTypes()
            .SelectMany(type => type.GetFields(BindingFlags.Public | BindingFlags.Static))
            .Where(field => field.FieldType == typeof(LocalisationKey))
            .Select(field => field.GetValue(null)!.ToString()!)
            .ToList();

        keys.ShouldNotBeEmpty();
        keys.ShouldAllBe(key => english.ContainsKey(key));
    }

    [Fact]
    public void FallBackToEnglishForAnUnknownLanguage()
        => LocalisationService.Load(scraper, "xx-XX").Get(SettingsText.Save).ShouldBe("Save");

    [Fact]
    public void UseSpanishWhenAsked()
        => LocalisationService.Load(scraper, "es-ES").Get(SettingsText.Save).ShouldBe("Guardar");
}
