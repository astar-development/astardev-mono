using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AStarDev.PhotoAndFileManager.Localisation;

/// <summary>A key in the photo and file manager's localisation catalogue.</summary>
public readonly record struct LocalisationKey
{
    private LocalisationKey(string value) => Value = value;

    internal string Value { get; }

    internal static LocalisationKey From(string value) => new(value);

    /// <inheritdoc/>
    public override string ToString() => Value;
}

/// <summary>Reads the embedded <c>Localisation/Strings/&lt;language&gt;/&lt;Feature&gt;.json</c> files, as the CloudSync UI does.</summary>
internal static class LocalisationCatalogue
{
    private const string Folder = "Localisation/Strings/";

    /// <summary>The texts of every language with a folder, by language then key. A malformed file throws: it is a build mistake, caught by the tests.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> LoadAll(Assembly assembly)
        => assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(Folder, StringComparison.Ordinal) && name.EndsWith(".json", StringComparison.Ordinal))
            .GroupBy(name => name[Folder.Length..name.IndexOf('/', Folder.Length)])
            .ToDictionary(language => language.Key, language => (IReadOnlyDictionary<string, string>)language
                .SelectMany(name => Read(assembly, name))
                .ToDictionary(pair => pair.Key, pair => pair.Value));

    private static Dictionary<string, string> Read(Assembly assembly, string name)
    {
        using var stream = assembly.GetManifestResourceStream(name)!;

        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [];
    }
}

/// <summary>Supplies every user-visible text, so no view or view model holds a literal.</summary>
/// <param name="catalogues">Texts by language, then by key.</param>
/// <param name="language">The language in use; one without texts falls back to <see cref="DefaultLanguage"/>.</param>
internal sealed partial class LocalisationService(IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> catalogues, string language)
{
    /// <summary>The language every key must exist in, and the fallback for the rest.</summary>
    public const string DefaultLanguage = "en-GB";

    /// <summary>The service for <paramref name="language"/> with the texts embedded in <paramref name="assembly"/>.</summary>
    public static LocalisationService Load(Assembly assembly, string language) => new(LocalisationCatalogue.LoadAll(assembly), language);

    /// <summary>The text for <paramref name="key"/>; the default language's when the language has none; <c>!key!</c> when neither has it.</summary>
    public string Get(LocalisationKey key) => Find(language, key.Value) ?? Find(DefaultLanguage, key.Value) ?? $"!{key}!";

    /// <summary>The text for <paramref name="key"/> with each <c>{name}</c> placeholder replaced by the matching parameter.</summary>
    public string Format(LocalisationKey key, params (string Name, object? Value)[] parameters)
        => Placeholder().Replace(Get(key), match => parameters.FirstOrDefault(parameter => parameter.Name == match.Groups[1].Value) is { Name: not null } found ? Convert.ToString(found.Value, System.Globalization.CultureInfo.CurrentCulture) ?? string.Empty : match.Value);

    private string? Find(string catalogueLanguage, string key) => catalogues.TryGetValue(catalogueLanguage, out var catalogue) && catalogue.TryGetValue(key, out var text) ? text : null;

    [GeneratedRegex(@"\{(\w+)\}")]
    private static partial Regex Placeholder();
}
