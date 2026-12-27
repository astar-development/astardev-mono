using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Search;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Search;

/// <summary>Finds the same files whatever is asked, and records the filters.</summary>
internal sealed class FakeSearch : IFileSearch
{
    public SearchOptions Options { get; set; } = new([], []);

    /// <summary>The files every search finds, in order.</summary>
    public List<FoundFile> Results { get; } = [];

    /// <summary>When set, every search fails with this message.</summary>
    public string? Failure { get; set; }

    /// <summary>Every search asked for, oldest first.</summary>
    public List<(FileSearchCriteria Criteria, int Skip)> Asked { get; } = [];

    public Task<Result<SearchOptions, string>> OptionsAsync(CancellationToken cancellationToken) => Task.FromResult<Result<SearchOptions, string>>(Options);

    public Task<Result<FileSearchPage, string>> SearchAsync(FileSearchCriteria criteria, int skip, int take, CancellationToken cancellationToken)
    {
        Asked.Add((criteria, skip));
        List<FoundFile> page = [.. Results.Skip(skip).Take(take)];

        return Task.FromResult<Result<FileSearchPage, string>>(Failure is { } reason ? reason : new FileSearchPage(page, Results.Count, skip + page.Count, skip + page.Count < Results.Count));
    }
}
