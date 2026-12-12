using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Answers <see cref="GetSearchCategories"/> from the category and term stores, counting files through the <see cref="IFileSearchStore"/> so each count matches what search finds.</summary>
internal sealed class SearchCategoriesQuery(ICategoryStore categories, ITermStore terms, IFileSearchStore files)
{
    /// <summary>Reads the categories, the terms and how many files each term has.</summary>
    /// <returns>The categories in name order, each with its active terms linked to at least one file in text order; a category with no such term is left out. <see cref="HandlerFailed"/> carries the store's failure worded for the user. Cancellation propagates as
    /// <see cref="OperationCanceledException"/>.</returns>
    public Task<Result<SearchCategoriesView, IpcError>> HandleAsync(GetSearchCategories query, CancellationToken cancellationToken)
        => Read(categories.ListAsync(cancellationToken))
            .BindAsync(categoryList => Read(terms.ListAsync(cancellationToken))
                .BindAsync(async Task<Result<SearchCategoriesView, IpcError>> (termList) => (await files.CountFilesByTermAsync(cancellationToken).MapErrorAsync(FilesFailed))
                    .Map(counts => View(categoryList, termList, counts))));

    private static Task<Result<T, IpcError>> Read<T>(Task<Result<T, ClassificationError>> read) => read.MapErrorAsync(Failed);

    private static IpcError Failed(ClassificationError error) => new HandlerFailed(ClassificationErrorMessages.Describe(error, "read", "categories"));

    private static IpcError FilesFailed(StoreError error) => new HandlerFailed(StoreErrorMessages.Describe(error, "read", "files"));

    private static SearchCategoriesView View(IReadOnlyList<Category> categories, IReadOnlyList<Term> terms, IReadOnlyDictionary<TermId, int> counts)
    {
        var linked = terms.Where(term => term.Status == TermStatus.Active && counts.GetValueOrDefault(term.Id) > 0).ToLookup(term => term.CategoryId);

        return new SearchCategoriesView([.. categories.Where(category => linked.Contains(category.Id)).OrderBy(category => category.Name, StringComparer.OrdinalIgnoreCase)
            .Select(category => new SearchCategoryView(category.Id.Value, category.Name, [.. linked[category.Id].OrderBy(term => term.Text, StringComparer.OrdinalIgnoreCase).Select(term => new SearchTermView(term.Id.Value, term.Text, counts[term.Id]))]))]);
    }
}
