using System.Reflection;
using System.Text.Json;
using AStarDev.FunctionalParadigm;

namespace AStarDev.PhotoAndFileManager.Classification.Seeding;

/// <summary>Categories and terms to start with.</summary>
/// <param name="Version">Changes whenever the seed does.</param>
/// <param name="Categories">The category names.</param>
/// <param name="Terms">The terms.</param>
internal sealed record ClassificationSeed(string Version, IReadOnlyList<string> Categories, IReadOnlyList<SeedTerm> Terms)
{
    private const string Folder = "Classification/Seed/";

    /// <summary>Reads the seed shipped in the app.</summary>
    /// <returns>The seed; or why it is invalid.</returns>
    public static Result<ClassificationSeed, string> Shipped() => Try.Run(() =>
    {
        var assembly = Assembly.GetExecutingAssembly();
        List<string> versions = [];
        List<string> categories = [];
        List<SeedTerm> terms = [];
        foreach (var name in assembly.GetManifestResourceNames().Where(name => name.StartsWith(Folder, StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            using var file = JsonDocument.Parse(assembly.GetManifestResourceStream(name)!);
            if (file.RootElement.TryGetProperty("version", out var version)) versions.Add(version.GetString()!);
            if (file.RootElement.TryGetProperty("categories", out var named)) categories.AddRange(named.EnumerateArray().Select(category => category.GetProperty("name").GetString()!));
            if (file.RootElement.TryGetProperty("terms", out var listed)) terms.AddRange(listed.EnumerateArray().Select(term => new SeedTerm(term.GetProperty("text").GetString()!, term.GetProperty("category").GetString()!)));
        }

        return new ClassificationSeed(string.Join('+', versions.Distinct()), categories, terms);
    }).ToResult(exception => exception.GetType().Name);
}

/// <summary>A term of the seed.</summary>
/// <param name="Text">The term's text.</param>
/// <param name="Category">The name of its category.</param>
internal sealed record SeedTerm(string Text, string Category);
