using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Answers <see cref="SearchFiles"/> from the <see cref="IFileSearchStore"/>.</summary>
internal sealed class FileSearchQuery(IFileSearchStore files)
{
    private const int MaxTake = 100;
    private const int MaxTextLength = 255;

    /// <summary>Reads one page of the matching files.</summary>
    /// <returns>The page; a negative <see cref="SearchFiles.Skip"/> counts as zero and a <see cref="SearchFiles.Take"/> outside 1 to 100 is brought into that range, and the name and term are cut to 255 characters. <see cref="HandlerFailed"/> carries the store's failure worded for the user.
    /// Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public async Task<Result<FileSearchView, IpcError>> HandleAsync(SearchFiles query, CancellationToken cancellationToken)
        => await files.SearchAsync(Criteria(query), cancellationToken) switch
        {
            Ok<FileSearchPage, StoreError> page => new Ok<FileSearchView, IpcError>(new FileSearchView(page.Value.Total, [.. page.Value.Files.Select(ToView)])),
            Fail<FileSearchPage, StoreError> fail => new Fail<FileSearchView, IpcError>(new HandlerFailed(StoreErrorMessages.Describe(fail.Error, "read", "files"))),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    private static FileSearchCriteria Criteria(SearchFiles query)
        => new(Capped(query.Name), query.LargerThan, query.SmallerThan, [.. query.TermIds.Select(id => new TermId(id))], Order(query.Sort), query.Descending, Math.Max(query.Skip, 0), Math.Clamp(query.Take, 1, MaxTake), Capped(query.Term))
        {
            Account = query.AccountId is { } account ? Option.Some(new AccountId(account)) : Option.None<AccountId>(),
            ModifiedFrom = Option.FromNullable(query.ModifiedFrom),
            ModifiedBefore = Option.FromNullable(query.ModifiedBefore),
            Extensions = query.ImagesOnly ? ImageExtensions.All : [],
            IncludeFolders = query.IncludeFolders,
            TermInsideWords = query.TermInsideWords
        };

    private static string Capped(string text) => text.Length > MaxTextLength ? text[..MaxTextLength] : text;

    private static FileSearchSort Order(FileSearchOrder order) => order switch
    {
        FileSearchOrder.Size => FileSearchSort.Size,
        FileSearchOrder.Category => FileSearchSort.Category,
        _ => FileSearchSort.Name
    };

    private static FileSearchResultView ToView(FoundFile file)
        => new(file.ItemId.Value, file.Path.Value, file.Size, file.Categories, file.AccountName, file.IsOnDisk ? Path.Combine(file.LocalRootPath, file.Path.Value) : null, file.Term.ToNullable());
}
