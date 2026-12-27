using System.Reflection;
using AStarDev.PhotoAndFileManager.Localisation;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Localisation;

public sealed class LocalisationShould
{
    private static readonly Assembly photoManager = typeof(LocalisationService).Assembly;

    [Fact]
    public void have_the_same_keys_in_every_language()
    {
        var catalogues = LocalisationCatalogue.LoadAll(photoManager);

        catalogues.Keys.ShouldBe(["en-GB", "es-ES"], ignoreOrder: true);
        catalogues["es-ES"].Keys.Order().ShouldBe(catalogues["en-GB"].Keys.Order());
    }

    [Fact]
    public void have_a_text_for_every_key_in_code()
    {
        var english = LocalisationCatalogue.LoadAll(photoManager)["en-GB"];
        var keys = photoManager.GetTypes()
            .SelectMany(type => type.GetFields(BindingFlags.Public | BindingFlags.Static))
            .Where(field => field.FieldType == typeof(LocalisationKey))
            .Select(field => field.GetValue(null)!.ToString()!)
            .ToList();

        keys.ShouldNotBeEmpty();
        keys.ShouldAllBe(key => english.ContainsKey(key));
    }

    [Fact]
    public void fall_back_to_english_for_an_unknown_language()
        => LocalisationService.Load(photoManager, "xx-XX").Get(PhotoManagerText.WindowTitle).ShouldBe("Photo and File Manager");

    [Fact]
    public void use_spanish_when_asked()
        => LocalisationService.Load(photoManager, "es-ES").Get(PhotoManagerText.WindowTitle).ShouldBe("Gestor de fotos y archivos");
}
