using System.Collections.Immutable;
using System.Reflection;
using System.Text.Json;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Classification.Seeding;

/// <summary>Loads every embedded seed JSON file under a resource prefix and merges them into one seed. The versions of the files are joined with a plus sign.</summary>
/// <param name="assembly">The assembly holding the embedded seed files.</param>
/// <param name="resourcePrefix">The manifest resource name prefix that selects the seed files.</param>
internal sealed class EmbeddedClassificationSeedSource(Assembly assembly, string resourcePrefix) : IClassificationSeedSource
{
    /// <inheritdoc />
    public Task<Result<ClassificationSeed, InvalidSeed>> LoadAsync(CancellationToken cancellationToken)
        => Task.FromResult(Read());

    private static JsonElement[] Items(JsonElement root, string property) => root.TryGetProperty(property, out var items) ? [.. items.EnumerateArray()] : [];

    private static SeedTerm ToTerm(JsonElement term) => new(term.GetProperty("text").GetString() ?? string.Empty, term.GetProperty("category").GetString() ?? string.Empty);

    private static string VersionOf(JsonElement root) => root.TryGetProperty("version", out var version) ? version.GetString() ?? string.Empty : string.Empty;

    private Result<ClassificationSeed, InvalidSeed> Read()
    {
        var names = assembly.GetManifestResourceNames().Where(name => name.StartsWith(resourcePrefix, StringComparison.Ordinal) && name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal).ToList();

        return names.Count == 0
            ? new Fail<ClassificationSeed, InvalidSeed>(new InvalidSeed("No seed files."))
            : names.Fold(ImmutableList<JsonElement>.Empty, (roots, name) => Parse(name).Map(root => roots.Add(root))).Bind(roots => Try.Run(() => SeedOf(roots)).ToResult(Malformed));
    }

    private static ClassificationSeed SeedOf(ImmutableList<JsonElement> roots)
    {
        var versions = roots.Select(VersionOf).Where(version => version.Length > 0).Distinct();
        var categories = roots.SelectMany(root => Items(root, "categories")).Select(category => category.GetProperty("name").GetString() ?? string.Empty);

        return new ClassificationSeed(string.Join('+', versions), [.. categories], [.. roots.SelectMany(root => Items(root, "terms")).Select(ToTerm)]);
    }

    private Result<JsonElement, InvalidSeed> Parse(string resourceName)
        => Option.FromNullable(assembly.GetManifestResourceStream(resourceName)).Match(
            stream => Try.Run(() => ParseStream(stream)).ToResult(Malformed),
            () => new Fail<JsonElement, InvalidSeed>(new InvalidSeed("Seed file missing.")));

    private static JsonElement ParseStream(Stream stream)
    {
        using var owned = stream;
        using var document = JsonDocument.Parse(owned);

        return document.RootElement.Clone();
    }

    private static InvalidSeed Malformed(Exception exception) => new(exception.GetType().Name);
}
