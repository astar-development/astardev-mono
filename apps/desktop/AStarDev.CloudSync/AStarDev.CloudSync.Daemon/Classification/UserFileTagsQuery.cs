using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Answers <see cref="ListUserFileTags"/> from the <see cref="IFileClassificationStore"/>. Refused in recovery mode.</summary>
internal sealed class UserFileTagsQuery(IFileClassificationStore links, IDatabaseState databaseState)
{
    /// <summary>The most tags of one page: each is two ids, under 100 bytes of JSON, so a full page fits the 1 MiB frame.</summary>
    public const int MaxTake = 8000;

    private const string RecoveryMessage = "Tags cannot be listed while the database is in recovery mode.";

    /// <summary>Reads one page of the user's tags.</summary>
    /// <returns>The page; a <see cref="ListUserFileTags.Take"/> outside 1 to <see cref="MaxTake"/> is brought into that range. <see cref="HandlerFailed"/> in recovery mode or carrying the store's failure worded for the user.
    /// Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public async Task<Result<UserFileTagsView, IpcError>> HandleAsync(ListUserFileTags query, CancellationToken cancellationToken)
    {
        if (databaseState.Mode == DatabaseMode.Recovery) return new Fail<UserFileTagsView, IpcError>(new HandlerFailed(RecoveryMessage));

        var after = query.After is { } tag ? Option.Some(new UserFileLink(new ItemId(tag.ItemId), new TermId(tag.TermId))) : Option.None<UserFileLink>();

        return await links.ListUserLinksAsync(after, Math.Clamp(query.Take, 1, MaxTake), cancellationToken) switch
        {
            Ok<UserFileLinksPage, ClassificationError> page => new Ok<UserFileTagsView, IpcError>(
                new UserFileTagsView([.. page.Value.Links.Select(link => new UserFileTagView(link.ItemId.Value, link.TermId.Value))], page.Value.HasMore, page.Value.Total is Option<long>.Some total ? total.Value : null)),
            Fail<UserFileLinksPage, ClassificationError> fail => new Fail<UserFileTagsView, IpcError>(new HandlerFailed(ClassificationErrorMessages.Describe(fail.Error, "read", "tags"))),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }
}
