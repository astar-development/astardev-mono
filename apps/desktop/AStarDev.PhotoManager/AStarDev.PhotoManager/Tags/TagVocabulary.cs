using System.Security.Cryptography;
using System.Text;
using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.Daemon;

namespace AStarDev.PhotoManager.Tags;

/// <summary>One label a photo can be tagged with: a CloudSync term in its category.</summary>
/// <param name="Category">The CloudSync category, such as <c>Scene</c>.</param>
/// <param name="Term">The term, such as <c>beach</c>.</param>
internal sealed record TagLabel(string Category, string Term)
{
    /// <summary>
    /// What CLIP's text encoder is given for the label: CLIP matches a sentence about a photo better than a bare word, and naming the kind of thing
    /// keeps a car make such as "swift" or "escort" from matching the ordinary word.
    /// </summary>
    public string Prompt => Category switch
    {
        TagVocabulary.Colour => $"a photo of something {Term}",
        TagVocabulary.Car => $"a photo of a {Term} car",
        TagVocabulary.Clothing => $"a photo of a person wearing {Term}",
        _ => $"a photo of a {Term}"
    };
}

/// <summary>
/// The labels photos are scored against: the active terms of CloudSync's <c>Object</c>, <c>Colour</c>, <c>Clothing</c> and <c>Car</c> categories, read over IPC,
/// and a <c>Scene</c> category of <see cref="SceneStarters"/> and any scene terms the user added. A term the user ignored in CloudSync is left out.
/// </summary>
internal static class TagVocabulary
{
    /// <summary>The colour category; its labels are worded differently.</summary>
    public const string Colour = "Colour";

    /// <summary>The car category; its labels name the car.</summary>
    public const string Car = "Car";

    /// <summary>The clothing category; its labels say someone wears it.</summary>
    public const string Clothing = "Clothing";

    /// <summary>The scene category, created in CloudSync by the first scene tag sent.</summary>
    public const string Scene = "Scene";

    /// <summary>How many terms one query asks for; the daemon answers at most 500.</summary>
    public const int PageSize = 500;

    // Bump when the prompts change, so every photo is scored again.
    private const string PromptVersion = "2";

    /// <summary>The CloudSync categories whose terms photos are scored against.</summary>
    public static readonly IReadOnlyList<string> Categories = ["Object", Colour, Clothing, Car, Scene];

    /// <summary>The scene terms photos are scored against before the user adds any.</summary>
    public static readonly IReadOnlyList<string> SceneStarters =
        ["beach", "mountain", "snow", "city", "sunset", "food", "pet", "document", "screenshot", "forest", "garden", "lake", "party", "concert", "night sky", "countryside"];

    /// <summary>Reads the labels from CloudSync.</summary>
    /// <param name="client">A connected IPC client.</param>
    /// <returns>The labels, each once, in category then term order; or why the terms could not be read.</returns>
    public static async Task<Result<IReadOnlyList<TagLabel>, string>> ReadAsync(IIpcClient client, CancellationToken cancellationToken)
    {
        var terms = new List<TagLabel>();
        var ignored = new HashSet<TagLabel>();
        for (var skip = 0; ; skip += PageSize)
        {
            var page = await client.QueryAsync(new GetClassificationTerms(Skip: skip, Take: PageSize), cancellationToken);
            if (page is Fail<ClassificationTermsView, IpcError> failed) return FileTagging.Describe(failed.Error);

            var view = ((Ok<ClassificationTermsView, IpcError>)page).Value;
            var categories = view.Categories.Where(category => Categories.Contains(category.Name, StringComparer.OrdinalIgnoreCase))
                .ToDictionary(category => category.Id, category => Categories.First(name => name.Equals(category.Name, StringComparison.OrdinalIgnoreCase)));
            foreach (var term in view.Terms.Where(term => categories.ContainsKey(term.CategoryId)))
            {
                var label = new TagLabel(categories[term.CategoryId], term.Text.ToLowerInvariant());
                if (term.Ignored) _ = ignored.Add(label);
                else terms.Add(label);
            }

            if (view.Terms.Count == 0 || skip + view.Terms.Count >= view.Total) break;
        }

        // A starter another category already has, such as Object's "beach", would only send the same word twice.
        var starters = SceneStarters.Where(term => !terms.Concat(ignored).Any(label => label.Term == term && label.Category != Scene)).Select(term => new TagLabel(Scene, term));

        return new Ok<IReadOnlyList<TagLabel>, string>([.. terms.Concat(starters).Distinct().Where(label => !ignored.Contains(label))
            .OrderBy(label => label.Category, StringComparer.Ordinal).ThenBy(label => label.Term, StringComparer.Ordinal)]);
    }

    /// <summary>A short key that changes whenever the labels or their prompts do, recorded with each photo it scored.</summary>
    public static string Key(IEnumerable<TagLabel> labels)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', labels.Select(label => $"{label.Category}\t{label.Prompt}").Prepend(PromptVersion)))))[..16];
}
