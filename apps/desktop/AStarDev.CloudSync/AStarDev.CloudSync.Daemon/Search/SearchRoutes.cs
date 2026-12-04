using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Routes for searching files.</summary>
internal sealed class SearchRoutes(FileSearchQuery fileSearch, SearchCategoriesQuery searchCategories) : IIpcRouteGroup
{
    /// <inheritdoc/>
    public void Map(IIpcServer server)
    {
        server.MapQuery<SearchFiles, FileSearchView>(fileSearch.HandleAsync);
        server.MapQuery<GetSearchCategories, SearchCategoriesView>(searchCategories.HandleAsync);
    }
}
