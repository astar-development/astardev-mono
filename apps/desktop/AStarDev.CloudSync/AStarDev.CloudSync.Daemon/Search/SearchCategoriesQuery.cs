using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Answers <see cref="GetSearchCategories"/> from the <see cref="ICategoryStore"/>.</summary>
internal sealed class SearchCategoriesQuery(ICategoryStore categories)
{
    /// <summary>Reads every category in name order.</summary>
    /// <returns>The categories. <see cref="HandlerFailed"/> carries the store's failure worded for the user. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public async Task<Result<SearchCategoriesView, IpcError>> HandleAsync(GetSearchCategories query, CancellationToken cancellationToken)
        => await categories.ListAsync(cancellationToken) switch
        {
            Ok<IReadOnlyList<Category>, ClassificationError> list => new Ok<SearchCategoriesView, IpcError>(new SearchCategoriesView([.. list.Value.OrderBy(category => category.Name, StringComparer.OrdinalIgnoreCase).Select(category => new ClassificationCategoryView(category.Id.Value, category.Name))])),
            Fail<IReadOnlyList<Category>, ClassificationError> fail => new Fail<SearchCategoriesView, IpcError>(new HandlerFailed(ClassificationErrorMessages.Describe(fail.Error, "read", "categories"))),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
}
