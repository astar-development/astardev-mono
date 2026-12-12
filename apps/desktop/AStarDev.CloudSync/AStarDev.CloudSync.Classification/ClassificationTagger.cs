using AStarDev.CloudSync.Classification.Engine;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Classification;

/// <summary>Finds or adds external terms through the category and term stores. Terms are only ever added, never updated, so an edited or ignored term stays as it is.</summary>
/// <param name="categories">Stores categories.</param>
/// <param name="terms">Stores terms.</param>
internal sealed class ClassificationTagger(ICategoryStore categories, ITermStore terms) : IClassificationTagger
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyDictionary<ExternalTag, TermId>, ClassificationError>> FindOrAddExternalAsync(IReadOnlyCollection<ExternalTag> tags, CancellationToken cancellationToken)
    {
        var valid = tags.Distinct().Select(Normalised).OfType<(ExternalTag Tag, string Category, string Text)>().ToList();
        var categoryIds = new Dictionary<string, CategoryId>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in valid.Select(tag => tag.Category).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            switch (await categories.GetOrAddAsync(new Category(new CategoryId(Guid.NewGuid()), name), cancellationToken).ConfigureAwait(false))
            {
                case Ok<Category, ClassificationError> category:
                    categoryIds[name] = category.Value.Id;
                    break;
                case Fail<Category, ClassificationError> fail:
                    return new Fail<IReadOnlyDictionary<ExternalTag, TermId>, ClassificationError>(fail.Error);
            }
        }

        var wanted = valid.Select(tag => (tag.Tag, Key: (categoryIds[tag.Category], tag.Text))).ToList();

        return await StoredAsync(wanted.Select(tag => tag.Key).ToHashSet(), cancellationToken).ConfigureAwait(false) switch
        {
            Ok<Dictionary<(CategoryId, string), Term>, ClassificationError> stored => new Ok<IReadOnlyDictionary<ExternalTag, TermId>, ClassificationError>(
                wanted.Where(tag => stored.Value.TryGetValue(tag.Key, out var term) && term.Status == TermStatus.Active).ToDictionary(tag => tag.Tag, tag => stored.Value[tag.Key].Id)),
            Fail<Dictionary<(CategoryId, string), Term>, ClassificationError> fail => new Fail<IReadOnlyDictionary<ExternalTag, TermId>, ClassificationError>(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyDictionary<ExternalTag, TermId>, ClassificationError>> FindExternalAsync(IReadOnlyCollection<ExternalTag> tags, CancellationToken cancellationToken)
    {
        var listed = await categories.ListAsync(cancellationToken).ConfigureAwait(false);
        if (listed is Fail<IReadOnlyList<Category>, ClassificationError> unlisted) return new Fail<IReadOnlyDictionary<ExternalTag, TermId>, ClassificationError>(unlisted.Error);

        var categoryIds = new Dictionary<string, CategoryId>(StringComparer.OrdinalIgnoreCase);
        foreach (var category in ((Ok<IReadOnlyList<Category>, ClassificationError>)listed).Value) categoryIds.TryAdd(category.Name, category.Id);

        var read = await ListAsync(cancellationToken).ConfigureAwait(false);
        if (read is Fail<Dictionary<(CategoryId, string), Term>, ClassificationError> unread) return new Fail<IReadOnlyDictionary<ExternalTag, TermId>, ClassificationError>(unread.Error);

        var stored = ((Ok<Dictionary<(CategoryId, string), Term>, ClassificationError>)read).Value;

        return new Ok<IReadOnlyDictionary<ExternalTag, TermId>, ClassificationError>(tags.Distinct().Select(Normalised)
            .OfType<(ExternalTag Tag, string Category, string Text)>()
            .Where(tag => categoryIds.TryGetValue(tag.Category, out var id) && stored.ContainsKey((id, tag.Text)))
            .ToDictionary(tag => tag.Tag, tag => stored[(categoryIds[tag.Category], tag.Text)].Id));
    }

    private static (ExternalTag Tag, string Category, string Text)? Normalised(ExternalTag tag)
        => tag.CategoryName.Trim() is { Length: > 0 } category && ClassificationText.NormaliseTerm(tag.Text) is Option<string>.Some text ? (tag, category, text.Value) : null;

    // AddMissingAsync skips a term another writer added meanwhile, and the second listing then finds it.
    private async Task<Result<Dictionary<(CategoryId, string), Term>, ClassificationError>> StoredAsync(HashSet<(CategoryId CategoryId, string Text)> keys, CancellationToken cancellationToken)
    {
        var listed = await ListAsync(cancellationToken).ConfigureAwait(false);
        if (listed is not Ok<Dictionary<(CategoryId, string), Term>, ClassificationError> stored) return listed;

        Term[] missing = [.. keys.Where(key => !stored.Value.ContainsKey(key)).Select(key => new Term(new TermId(Guid.NewGuid()), key.Text, key.CategoryId, TermSource.External, TermStatus.Active))];
        if (missing.Length == 0) return stored;

        return await terms.AddMissingAsync(missing, cancellationToken).ConfigureAwait(false) is Fail<Unit, ClassificationError> failed
            ? new Fail<Dictionary<(CategoryId, string), Term>, ClassificationError>(failed.Error)
            : await ListAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<Dictionary<(CategoryId, string), Term>, ClassificationError>> ListAsync(CancellationToken cancellationToken)
        => (await terms.ListAsync(cancellationToken).ConfigureAwait(false)).Map(all => all.ToDictionary(term => (term.CategoryId, term.Text)));
}
