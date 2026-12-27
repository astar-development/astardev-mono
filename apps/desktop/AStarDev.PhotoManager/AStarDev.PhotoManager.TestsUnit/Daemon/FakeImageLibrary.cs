using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;

namespace AStarDev.PhotoManager.TestsUnit.Daemon;

/// <summary>The daemon's image files in memory, answering <see cref="ListImageFiles"/> the way the daemon does: keyset pages, a change cursor, removed items and the full-resync signal.</summary>
internal sealed class FakeImageLibrary
{
    public static readonly Guid Account = Guid.NewGuid();

    private static readonly DateTimeOffset Modified = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly Dictionary<Guid, (ImageFileView File, long Change)> files = [];
    private readonly Dictionary<Guid, long> removed = [];
    private long pruneFloor;

    /// <summary>The highest change number issued.</summary>
    public long Counter { get; private set; }

    /// <summary>The most entries one page holds, like the daemon's own cap.</summary>
    public int PageSize { get; set; } = 1000;

    /// <summary>When set, the listing query with this 1-based number fails, as if the daemon stopped mid-listing.</summary>
    public int? FailOnQuery { get; set; }

    /// <summary>Runs once, after the next page is answered.</summary>
    public Action? AfterFirstPage { get; set; }

    /// <summary>Every listing query asked, oldest first.</summary>
    public List<ListImageFiles> Asked { get; } = [];

    /// <summary>The files, in item id order.</summary>
    public IReadOnlyList<ImageFileView> Files => [.. files.Values.Select(entry => entry.File).OrderBy(file => file.ItemId)];

    /// <summary>Adds a new image file.</summary>
    public ImageFileView Add(string relativePath, string? hash = "hash-1", FileKind kind = FileKind.Image)
    {
        var file = new ImageFileView(Guid.NewGuid(), Account, "ada@example.com", relativePath, $"/home/ada/OneDrive/{relativePath}", 1_000, hash, Modified, Modified, [Guid.NewGuid()]) { Kind = kind };
        Put(file);

        return file;
    }

    /// <summary>Adds or changes a file, giving it the next change number.</summary>
    public void Put(ImageFileView file) => files[file.ItemId] = (file, ++Counter);

    /// <summary>Removes a file and keeps its tombstone.</summary>
    public void Remove(Guid itemId)
    {
        _ = files.Remove(itemId);
        removed[itemId] = ++Counter;
    }

    /// <summary>Removes a file and forgets every tombstone, as pruning does after 30 days, so an older cursor needs a full resync.</summary>
    public void RemoveAndForget(Guid itemId)
    {
        _ = files.Remove(itemId);
        removed.Clear();
        pruneFloor = ++Counter;
    }

    public Result<ImageFilePage, IpcError> List(ListImageFiles query)
    {
        Asked.Add(query);
        if (FailOnQuery == Asked.Count) return new Fail<ImageFilePage, IpcError>(new HandlerFailed("The listing failed."));
        if (query.SinceChange is { } cursor && (cursor < pruneFloor || cursor > Counter)) return new Ok<ImageFilePage, IpcError>(new ImageFilePage([], [], null, Counter, true));

        var since = query.SinceChange ?? long.MinValue;
        var entries = files.Values.Where(entry => entry.Change > since).Select(entry => (entry.File.ItemId, File: (ImageFileView?)entry.File))
            .Concat(query.SinceChange is null ? [] : removed.Where(entry => entry.Value > since).Select(entry => (ItemId: entry.Key, File: (ImageFileView?)null)))
            .Where(entry => query.AfterItemId is not { } after || entry.ItemId.CompareTo(after) > 0)
            .OrderBy(entry => entry.ItemId)
            .ToList();
        var page = entries.Take(Math.Min(query.Take, PageSize)).ToList();
        var answer = new ImageFilePage([.. page.Where(entry => entry.File is not null).Select(entry => entry.File!)], [.. page.Where(entry => entry.File is null).Select(entry => entry.ItemId)],
            entries.Count > page.Count ? page[^1].ItemId : null, Counter, false);
        var afterFirstPage = AfterFirstPage;
        AfterFirstPage = null;
        afterFirstPage?.Invoke();

        return new Ok<ImageFilePage, IpcError>(answer);
    }
}
