using System.Reflection;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Presentation.TestsUnit.Localisation;

public sealed class LocalisationCatalogueShould
{
    [Fact]
    public void merge_one_resource_per_feature()
    {
        var result = LocalisationCatalogue.Merge([new LocalisationResource("Common", """{"Common.A":"a"}"""), new LocalisationResource("Queue", """{"Queue.B":"b"}""")]);

        var ok = result.ShouldBeOfType<Ok<IReadOnlyDictionary<string, string>, LocalisationError>>();
        ok.Value["Common.A"].ShouldBe("a");
        ok.Value["Queue.B"].ShouldBe("b");
    }

    [Fact]
    public void reject_a_key_outside_its_feature()
    {
        var result = LocalisationCatalogue.Merge([new LocalisationResource("Queue", """{"Common.A":"a"}""")]);

        result.ShouldBeOfType<Fail<IReadOnlyDictionary<string, string>, LocalisationError>>().Error.Value.ShouldBeOfType<ForeignKey>();
    }

    [Fact]
    public void reject_a_duplicate_key()
    {
        var result = LocalisationCatalogue.Merge([new LocalisationResource("Common", """{"Common.A":"a"}"""), new LocalisationResource("Common", """{"Common.A":"b"}""")]);

        result.ShouldBeOfType<Fail<IReadOnlyDictionary<string, string>, LocalisationError>>().Error.Value.ShouldBeOfType<DuplicateKey>();
    }

    [Fact]
    public void reject_malformed_json()
    {
        var result = LocalisationCatalogue.Merge([new LocalisationResource("Common", "{not json")]);

        result.ShouldBeOfType<Fail<IReadOnlyDictionary<string, string>, LocalisationError>>().Error.Value.ShouldBeOfType<MalformedResource>();
    }

    [Fact]
    public void load_every_embedded_feature_file_for_the_default_language()
    {
        var result = LocalisationCatalogue.Load(typeof(LocalisationCatalogue).Assembly, "en-GB");

        result.ShouldBeOfType<Ok<IReadOnlyDictionary<string, string>, LocalisationError>>().Value.ShouldContainKey("Common.AppTitle");
    }

    [Fact]
    public void provide_a_typed_key_for_every_resource()
    {
        var resources = LocalisationCatalogue.Load(typeof(LocalisationCatalogue).Assembly, "en-GB")
            .ShouldBeOfType<Ok<IReadOnlyDictionary<string, string>, LocalisationError>>()
            .Value.Keys.Order(StringComparer.Ordinal).ToArray();
        var typedKeys = typeof(LocalisationKey).Assembly.GetTypes()
            .Where(type => type.Namespace == typeof(LocalisationKey).Namespace && type.Name.EndsWith("Text", StringComparison.Ordinal))
            .SelectMany(type => type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .Select(field => ((LocalisationKey)field.GetValue(null)!).Value)
            .Order(StringComparer.Ordinal)
            .ToArray();

        typedKeys.ShouldBe(resources);
    }

    [Fact]
    public void list_every_language_folder() => LocalisationCatalogue.Languages(typeof(LocalisationCatalogue).Assembly).ShouldBe(["en-GB", "es-ES"]);

    [Fact]
    public void load_the_texts_of_every_language()
    {
        var result = LocalisationCatalogue.LoadAll(typeof(LocalisationCatalogue).Assembly);

        var languages = result.ShouldBeOfType<Ok<IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>, LocalisationError>>().Value;
        languages.Keys.ShouldBe(["en-GB", "es-ES"], ignoreOrder: true);
        languages["en-GB"].ShouldContainKey("Common.AppTitle");
    }

    [Fact]
    public void load_nothing_for_a_language_without_resources()
    {
        var result = LocalisationCatalogue.Load(typeof(LocalisationCatalogue).Assembly, "xx-XX");

        result.ShouldBeOfType<Ok<IReadOnlyDictionary<string, string>, LocalisationError>>().Value.ShouldBeEmpty();
    }
}
