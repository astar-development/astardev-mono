using System.Collections.Immutable;
using System.Reflection;
using System.Text.Json;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Presentation.Localisation;

/// <summary>Merges the per-feature resource files of one language into a single key to text map.</summary>
internal static class LocalisationCatalogue
{
    private const string Folder = "Localisation/Strings/";

    private const string Extension = ".json";

    /// <summary>
    /// Reads every embedded <c>Localisation/Strings/&lt;language&gt;/&lt;Feature&gt;.json</c> of <paramref name="assembly"/> for <paramref name="language"/>, so a new feature adds a file and edits nothing shared.
    /// </summary>
    /// <returns>The merged texts; an empty map when no file exists for the language; or the first <see cref="LocalisationError"/> found.</returns>
    public static Result<IReadOnlyDictionary<string, string>, LocalisationError> Load(Assembly assembly, string language)
    {
        var prefix = $"{Folder}{language}/";
        var resources = assembly.GetManifestResourceNames()
            .Where(name => IsResourceOf(name, prefix))
            .Order(StringComparer.Ordinal)
            .Select(name => new LocalisationResource(FeatureOf(name, prefix), ReadText(assembly, name)))
            .ToList();

        return Merge(resources);
    }

    /// <summary>Reads the texts of every language that has a folder under <c>Localisation/Strings</c> of <paramref name="assembly"/>, so a new language adds a folder and edits no code.</summary>
    /// <returns>The texts by language, then by key; or the first <see cref="LocalisationError"/> found in any language.</returns>
    public static Result<IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>, LocalisationError> LoadAll(Assembly assembly)
        => Languages(assembly).Fold(ImmutableDictionary<string, IReadOnlyDictionary<string, string>>.Empty, (found, language) => Load(assembly, language).Map(texts => found.Add(language, texts)))
            .Map(found => (IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>)found);

    /// <summary>The languages with a folder of resource files in <paramref name="assembly"/>, in ordinal order; empty when there are none.</summary>
    public static IReadOnlyList<string> Languages(Assembly assembly)
        => [.. assembly.GetManifestResourceNames()
            .Select(PathOf)
            .Where(path => path.StartsWith(Folder, StringComparison.Ordinal) && path.IndexOf('/', Folder.Length) > Folder.Length)
            .Select(path => path[Folder.Length..path.IndexOf('/', Folder.Length)])
            .Distinct()
            .Order(StringComparer.Ordinal)];

    /// <summary>Merges the resources in order.</summary>
    /// <returns>The merged texts; <see cref="MalformedResource"/> for invalid JSON, <see cref="ForeignKey"/> for a key outside its feature, <see cref="DuplicateKey"/> for a key seen twice.</returns>
    public static Result<IReadOnlyDictionary<string, string>, LocalisationError> Merge(IEnumerable<LocalisationResource> resources)
        => resources.Fold(ImmutableDictionary<string, string>.Empty, (found, resource) => Parse(resource).Bind(texts => Added(found, resource.Feature, texts)))
            .Map(found => (IReadOnlyDictionary<string, string>)found);

    private static Result<IReadOnlyDictionary<string, string>, LocalisationError> Parse(LocalisationResource resource)
        => Try.Run<IReadOnlyDictionary<string, string>>(() => JsonSerializer.Deserialize<Dictionary<string, string>>(resource.Json) ?? [])
            .ToResult(exception => (LocalisationError)new MalformedResource(resource.Feature, exception.Message));

    private static Result<ImmutableDictionary<string, string>, LocalisationError> Added(ImmutableDictionary<string, string> merged, string feature, IReadOnlyDictionary<string, string> texts)
        => texts.Fold(merged, (found, pair) => With(found, feature, pair.Key, pair.Value));

    private static Result<ImmutableDictionary<string, string>, LocalisationError> With(ImmutableDictionary<string, string> merged, string feature, string key, string text)
    {
        if (!key.StartsWith($"{feature}.", StringComparison.Ordinal)) return new Fail<ImmutableDictionary<string, string>, LocalisationError>(new ForeignKey(feature, key));

        return merged.ContainsKey(key) ? new Fail<ImmutableDictionary<string, string>, LocalisationError>(new DuplicateKey(key)) : new Ok<ImmutableDictionary<string, string>, LocalisationError>(merged.Add(key, text));
    }

    private static bool IsResourceOf(string resourceName, string prefix)
    {
        var path = PathOf(resourceName);

        return path.StartsWith(prefix, StringComparison.Ordinal) && path.EndsWith(Extension, StringComparison.Ordinal) && path.IndexOf('/', prefix.Length) < 0;
    }

    private static string FeatureOf(string resourceName, string prefix) => PathOf(resourceName)[prefix.Length..^Extension.Length];

    private static string PathOf(string resourceName) => resourceName.Replace('\\', '/');

    private static string ReadText(Assembly assembly, string resourceName)
    {
        using var reader = new StreamReader(assembly.GetManifestResourceStream(resourceName)!);

        return reader.ReadToEnd();
    }
}
