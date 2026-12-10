using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;

/// <summary>The shipped en-GB texts, formatted by the given culture service.</summary>
internal static class EnglishTexts
{
    public static LocalisationService Create(ICultureService? culture = null)
        => new(culture ?? new CultureService("en-GB"), LocalisationCatalogue.LoadAll(typeof(LocalisationCatalogue).Assembly).ShouldBeOfType<Ok<IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>, LocalisationError>>().Value, "en-GB");
}
