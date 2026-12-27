using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification.Engine;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.Classification.Seeding;

/// <summary>Adds the seed's categories and terms once per seed version. Terms already stored, in any status, stay as they are.</summary>
/// <param name="store">Holds the categories and terms.</param>
/// <param name="load">Reads the seed.</param>
/// <param name="logger">Receives the outcome.</param>
internal sealed class ClassificationSeeder(ClassificationStore store, Func<Result<ClassificationSeed, string>> load, ILogger<ClassificationSeeder> logger)
{
    /// <summary>Applies the seed unless its version already is.</summary>
    /// <returns>Whether the seed is in place; when not, its version is not recorded, so the next start tries again.</returns>
    public async Task<bool> SeedAsync(CancellationToken cancellationToken)
    {
        if (load() is not Ok<ClassificationSeed, string> { Value: var seed }) return Failed("it could not be loaded");
        if (seed.Terms.Any(term => !seed.Categories.Contains(term.Category, StringComparer.OrdinalIgnoreCase))) return Failed("a term names an unknown category");

        var applied = await store.SeedVersionAsync(cancellationToken);
        if (applied is Ok<Option<string>, ClassificationError> { Value: Option<string>.Some version } && version.Value == seed.Version) return true;

        var stored = await applied.BindAsync(_ => ApplyAsync(seed, cancellationToken));
        if (stored is Fail<Unit, ClassificationError> failed) return Failed(failed.Error.Reason.ToString());

        ClassificationLog.SeedApplied(logger);

        return true;
    }

    private bool Failed(string reason)
    {
        ClassificationLog.SeedFailed(logger, reason);

        return false;
    }

    private async Task<Result<Unit, ClassificationError>> ApplyAsync(ClassificationSeed seed, CancellationToken cancellationToken)
    {
        var ids = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in seed.Categories.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var stored = await store.GetOrAddCategoryAsync(new Category(Guid.NewGuid(), name), cancellationToken);
            if (stored is Fail<Category, ClassificationError> failed) return failed.Error;

            ids[name] = ((Ok<Category, ClassificationError>)stored).Value.Id;
        }

        var terms = seed.Terms.Select(term => (Text: ClassificationText.NormaliseTerm(term.Text).GetValueOrDefault(string.Empty), Category: ids[term.Category])).Where(term => term.Text.Length > 0).Distinct()
            .Select(term => new Term(Guid.NewGuid(), term.Text, term.Category, TermSource.Seed, TermStatus.Active)).ToList();

        return await store.AddMissingTermsAsync(terms, cancellationToken).BindAsync(_ => store.SaveSeedVersionAsync(seed.Version, cancellationToken));
    }
}
