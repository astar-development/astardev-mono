using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Routes for classification categories, terms, suggestions, the files of a term and tagging files by path.</summary>
internal sealed class ClassificationTermRoutes(TermsQuery terms, TermFilesQuery termFiles, UserFileTagsQuery userTags, SuggestionsQuery suggestions, ClassificationCommands classification, TagFilesByPathHandler tagging) : IIpcRouteGroup
{
    /// <inheritdoc/>
    public void Map(IIpcServer server)
    {
        server.MapQuery<GetClassificationTerms, ClassificationTermsView>(terms.HandleAsync);
        server.MapQuery<GetTermFiles, TermFilesView>(termFiles.HandleAsync);
        server.MapQuery<ListUserFileTags, UserFileTagsView>(userTags.HandleAsync);
        server.MapQuery<GetClassificationSuggestions, ClassificationSuggestionsView>(suggestions.HandleAsync);
        server.MapCommand<AssignTerm>(classification.AssignAsync);
        server.MapCommand<PromoteSuggestion>(classification.PromoteAsync);
        server.MapCommand<IgnoreSuggestion>(classification.IgnoreAsync);
        server.MapCommand<CreateCategory>(classification.CreateCategoryAsync);
        server.MapCommand<RenameCategory>(classification.RenameCategoryAsync);
        server.MapCommand<DeleteCategory>(classification.DeleteCategoryAsync);
        server.MapCommand<CreateTerm>(classification.CreateTermAsync);
        server.MapCommand<UpdateTerm>(classification.UpdateTermAsync);
        server.MapCommand<DeleteTerm>(classification.DeleteTermAsync);
        server.MapCommand<TagFilesByPath>(tagging.HandleAsync);
        server.MapCommand<UntagFilesByPath>(tagging.HandleAsync);
        server.MapQuery<GetFileTagging, FileTaggingView>(tagging.HandleAsync);
    }
}
