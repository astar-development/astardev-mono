using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.Daemon;
using AStarDev.PhotoManager.Dashboard;
using AStarDev.PhotoManager.Localisation;
using AStarDev.PhotoManager.PhotoIndex;

namespace AStarDev.PhotoManager.Search;

/// <summary>
/// Finds files through CloudSync's file search, until the photo manager holds the terms itself; <see cref="IndexFileSearch"/> then takes over and this goes.
/// The date taken is known only to the photo index, so a date range keeps the results whose indexed photo was taken in it, reading on through CloudSync's pages until a page is filled.
/// </summary>
/// <param name="create">Creates a client for the CloudSync Daemon; one per search.</param>
/// <param name="database">The photo index, for the date taken and details of each result.</param>
/// <param name="localisation">The texts.</param>
internal sealed class CloudSyncFileSearch(Func<IIpcClient> create, PhotoDatabase database, LocalisationService localisation) : IFileSearch
{
    // With a date range most results may be dropped; this bounds the pages read for one load, so a scroll asks for more.
    private const int MaxPagesPerLoad = 10;

    /// <inheritdoc/>
    public IReadOnlyList<FileSearchSort> Sorts { get; } = [FileSearchSort.Name, FileSearchSort.Size, FileSearchSort.Category];

    /// <inheritdoc/>
    public async Task<Result<SearchOptions, string>> OptionsAsync(CancellationToken cancellationToken)
    {
        if (await DaemonConnection.OpenAsync(create, cancellationToken) is not Ok<IIpcClient, IpcError> connected) return localisation.Get(PhotoManagerText.Unavailable);

        await using var client = connected.Value;

        return (await (await client.QueryAsync(new GetAccounts(), cancellationToken))
            .BindAsync(async Task<Result<SearchOptions, IpcError>> (accounts) => (await client.QueryAsync(new GetSearchCategories(), cancellationToken))
                .Map(categories => new SearchOptions([.. accounts.Accounts.OrderBy(account => account.DisplayName, StringComparer.OrdinalIgnoreCase).Select(account => new AccountOption(account.Id, account.DisplayName))], categories.Categories))))
            .MapError(Failed);
    }

    /// <inheritdoc/>
    public async Task<Result<FileSearchPage, string>> SearchAsync(FileSearchCriteria criteria, int skip, int take, CancellationToken cancellationToken)
    {
        if (await DaemonConnection.OpenAsync(create, cancellationToken) is not Ok<IIpcClient, IpcError> connected) return localisation.Get(PhotoManagerText.Unavailable);

        await using var client = connected.Value;
        var query = Query(criteria) with { Skip = skip, Take = take };
        var byDateTaken = criteria.TakenFrom is not null || criteria.TakenBefore is not null;
        List<FoundFile> found = [];
        var total = 0;
        for (var pages = 0; pages < MaxPagesPerLoad && found.Count < take; pages++)
        {
            var answer = await client.QueryAsync(query, cancellationToken);
            if (answer is Fail<FileSearchView, IpcError> failed) return Failed(failed.Error);

            var page = ((Ok<FileSearchView, IpcError>)answer).Value;
            (total, query) = (page.Total, query with { Skip = query.Skip + page.Files.Count });
            var read = await FoundAsync(page.Files, criteria, cancellationToken);
            if (read is Fail<IReadOnlyList<FoundFile>, string> notRead) return localisation.Format(PhotoManagerText.SearchFailed, ("reason", notRead.Error));

            found.AddRange(((Ok<IReadOnlyList<FoundFile>, string>)read).Value);
            if (page.Files.Count == 0) return new FileSearchPage(found, byDateTaken ? null : total, query.Skip, false);
            if (query.Skip >= total) break;
        }

        return new FileSearchPage(found, byDateTaken ? null : total, query.Skip, query.Skip < total);
    }

    // CloudSync leaves out its size bounds, so each moves by a byte.
    private static SearchFiles Query(FileSearchCriteria criteria) => new(
        criteria.Name, criteria.SmallestSize - 1, criteria.LargestSize + 1, criteria.TermIds,
        criteria.Sort switch { FileSearchSort.Size => FileSearchOrder.Size, FileSearchSort.Category => FileSearchOrder.Category, _ => FileSearchOrder.Name }, criteria.Descending,
        Term: criteria.Term, AccountId: criteria.AccountId, ModifiedFrom: criteria.ModifiedFrom, ModifiedBefore: criteria.ModifiedBefore, ImagesOnly: criteria.PhotosOnly,
        IncludeFolders: criteria.IncludeFolders, TermInsideWords: criteria.TermInsideWords);

    // A result the photo index holds shows its indexed row, with the date taken; one it does not yet hold shows what CloudSync said, and is left out by a date range.
    private Task<Result<IReadOnlyList<FoundFile>, string>> FoundAsync(IReadOnlyList<FileSearchResultView> files, FileSearchCriteria criteria, CancellationToken cancellationToken)
        => database.ReadAsync<IReadOnlyList<FoundFile>>(async (context, token) =>
        {
            var categories = files.ToDictionary(file => file.ItemId, file => file.Categories);
            var indexed = (await IndexFileSearch.FoundAsync(context, [.. categories.Keys], id => categories[id], token)).ToDictionary(file => file.Photo.ItemId);

            return [.. files.Select(file => indexed.GetValueOrDefault(file.ItemId) ?? new FoundFile(FromResult(file, criteria.PhotosOnly), null, file.Categories))
                .Where(file => (criteria.TakenFrom is not { } from || file.Photo.DateTaken >= from) && (criteria.TakenBefore is not { } before || file.Photo.DateTaken < before))];
        }, cancellationToken);

    private static Photo FromResult(FileSearchResultView file, bool photosOnly) => new()
    {
        ItemId = file.ItemId, AccountName = file.AccountName, RelativePath = file.Path, LocalPath = file.LocalPath, Size = file.Size,
        Kind = photosOnly ? FileKind.Image : VideoExtensions.IsVideo(file.Path) ? FileKind.Video : FileKind.Other
    };

    private string Failed(IpcError error) => localisation.Format(PhotoManagerText.SearchFailed, ("reason", error switch
    {
        HandlerFailed failed => failed.Message,
        ConnectionFailed failed => failed.Reason,
        ConnectionLost lost => lost.Reason,
        _ => localisation.Get(PhotoManagerText.Unavailable)
    }));
}
