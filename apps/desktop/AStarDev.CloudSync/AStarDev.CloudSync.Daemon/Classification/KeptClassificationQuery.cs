using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Answers the two queries of the photo and file manager's one-time copy from the <see cref="IKeptClassificationStore"/>. Refused in recovery mode.</summary>
internal sealed class KeptClassificationQuery(IKeptClassificationStore store, IDatabaseState databaseState)
{
    /// <summary>The most terms of one page.</summary>
    public const int MaxTerms = 500;

    /// <summary>The most tags of one page: each is two ids, under 100 bytes of JSON, so a full page fits the 1 MiB frame.</summary>
    public const int MaxTags = 8000;

    private const string RecoveryMessage = "Terms and tags cannot be listed while the database is in recovery mode.";

    /// <summary>Reads every category and one page of the terms.</summary>
    /// <returns>The page; a <see cref="GetClassificationTerms.Take"/> outside 1 to <see cref="MaxTerms"/> is brought into that range. <see cref="HandlerFailed"/> in recovery mode, when there are no classifications, or carrying the store's failure worded for the user.
    /// Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public Task<Result<ClassificationTermsView, IpcError>> HandleAsync(GetClassificationTerms query, CancellationToken cancellationToken)
        => AnswerAsync(nameof(GetClassificationTerms), "terms", () => store.ListTermsAsync(Math.Max(query.Skip, 0), Math.Clamp(query.Take, 1, MaxTerms), cancellationToken), page => new ClassificationTermsView(
            [.. page.Categories.Select(category => new ClassificationCategoryView(category.Id, category.Name))],
            [.. page.Terms.Select(term => new ClassificationTermView(term.Id, term.Text, term.CategoryId, term.Source, term.Ignored))],
            page.Total));

    /// <summary>Reads one page of the user's tags.</summary>
    /// <returns>The page; a <see cref="ListUserFileTags.Take"/> outside 1 to <see cref="MaxTags"/> is brought into that range. It fails as the terms do.</returns>
    public Task<Result<UserFileTagsView, IpcError>> HandleAsync(ListUserFileTags query, CancellationToken cancellationToken)
        => AnswerAsync(
            nameof(ListUserFileTags),
            "tags",
            () => store.ListUserTagsAsync(query.After is { } tag ? Option.Some(new KeptTag(new ItemId(tag.ItemId), tag.TermId)) : Option.None<KeptTag>(), Math.Clamp(query.Take, 1, MaxTags), cancellationToken),
            page => new UserFileTagsView([.. page.Tags.Select(tag => new UserFileTagView(tag.ItemId.Value, tag.TermId))], page.HasMore, page.Total is Option<long>.Some total ? total.Value : null));

    private async Task<Result<TView, IpcError>> AnswerAsync<TPage, TView>(string query, string subject, Func<Task<Result<Option<TPage>, StoreError>>> read, Func<TPage, TView> view)
    {
        if (databaseState.Mode == DatabaseMode.Recovery) return new Fail<TView, IpcError>(new HandlerFailed(RecoveryMessage));

        return await read() switch
        {
            Ok<Option<TPage>, StoreError> { Value: Option<TPage>.Some page } => new Ok<TView, IpcError>(view(page.Value)),
            // The IPC server's words for a request it does not know, by which the copy tells that there is nothing to wait for.
            Ok<Option<TPage>, StoreError> => new Fail<TView, IpcError>(new HandlerFailed($"No handler is mapped for '{query}'.")),
            Fail<Option<TPage>, StoreError> fail => new Fail<TView, IpcError>(new HandlerFailed(StoreErrorMessages.Describe(fail.Error, "read", subject))),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }
}
