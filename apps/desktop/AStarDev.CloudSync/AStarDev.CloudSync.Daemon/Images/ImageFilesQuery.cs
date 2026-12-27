using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon;

/// <summary>
/// Answers <see cref="ListImageFiles"/> from the <see cref="IImageFileStore"/>, passing on its change cursor. Refused in recovery mode.
/// A page is cut short when its estimated JSON size would not fit one IPC frame, so long paths never break the message.
/// </summary>
internal sealed class ImageFilesQuery(IImageFileStore store, IDatabaseState databaseState)
{
    private const int MaxTake = 1000;
    private const string RecoveryMessage = "Image files cannot be listed while the database is in recovery mode.";

    // The frame holds 1 MiB; the rest is left for the envelope and the page's own fields.
    private const int MessageBudget = 1_000_000;

    // Property names, the kind, two ids, two dates, the size and the JSON punctuation of one file, rounded up; each listed text adds its own bytes and a comma.
    private const int FileOverhead = 470;

    // One quoted id and its comma.
    private const int IdBytes = 40;

    /// <summary>Reads one page of the image files.</summary>
    /// <returns>The page; a <see cref="ListImageFiles.Take"/> outside 1 to 1,000 is brought into that range. A page asking for changes after a cursor the store can no longer answer is empty and asks for a full resync.
    /// <see cref="HandlerFailed"/> in recovery mode or carrying the store's failure worded for the user. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public async Task<Result<ImageFilePage, IpcError>> HandleAsync(ListImageFiles query, CancellationToken cancellationToken)
    {
        if (databaseState.Mode == DatabaseMode.Recovery) return new Fail<ImageFilePage, IpcError>(new HandlerFailed(RecoveryMessage));

        var criteria = new ImageFileCriteria(query.AfterItemId is { } after ? Option.Some(new ItemId(after)) : Option.None<ItemId>(),
            query.SinceChange is { } since ? Option.Some(since) : Option.None<long>(), Extensions(query),
            Math.Clamp(query.Take, 1, MaxTake), query.IncludeOtherFiles);

        return await store.ListAsync(criteria, cancellationToken) switch
        {
            Ok<ImageFileListing, StoreError> listing => new Ok<ImageFilePage, IpcError>(Page(listing.Value)),
            Fail<ImageFileListing, StoreError> fail => new Fail<ImageFilePage, IpcError>(new HandlerFailed(StoreErrorMessages.Describe(fail.Error, "read", "image files"))),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    // With other files the store lists every file but the ones named, which are the videos when they were not asked for.
    private static IReadOnlyList<string> Extensions(ListImageFiles query)
        => (query.IncludeOtherFiles, query.IncludeVideos) switch
        {
            (true, true) => [],
            (true, false) => VideoExtensions.All,
            (false, true) => [.. ImageExtensions.All, .. VideoExtensions.All],
            (false, false) => ImageExtensions.All
        };

    private static ImageFilePage Page(ImageFileListing listing)
    {
        var files = new List<ImageFileView>();
        var removed = new List<Guid>();
        Guid? last = null;
        var used = 0;
        foreach (var entry in listing.Entries)
        {
            var file = entry.File is Option<ListedImageFile>.Some some ? View(entry.ItemId, some.Value) : null;
            var size = file is null ? IdBytes : FileOverhead + JsonBytes(file.AccountName) + JsonBytes(file.RelativePath) + JsonBytes(file.LocalPath) + JsonBytes(file.LocalHash) + (IdBytes * file.TermIds.Count)
                + file.Categories.Sum(text => JsonBytes(text) + 1) + file.Places.Sum(text => JsonBytes(text) + 1);
            if (used + size > MessageBudget && last is not null) return new ImageFilePage(files, removed, last, listing.ChangeCursor, listing.FullResyncRequired);

            used += size;
            last = entry.ItemId.Value;
            if (file is null) removed.Add(entry.ItemId.Value);
            else files.Add(file);
        }

        return new ImageFilePage(files, removed, listing.HasMore ? last : null, listing.ChangeCursor, listing.FullResyncRequired);
    }

    private static ImageFileView View(ItemId itemId, ListedImageFile file)
        => new(itemId.Value, file.AccountId.Value, file.AccountName, file.Path.Value, file.IsOnDisk ? Path.Combine(file.LocalRootPath, file.Path.Value) : null, file.Size, file.LocalHash.ToNullable(), file.ModifiedUtc, file.FirstSeenUtc,
            [.. file.TermIds.Select(term => term.Value)]) { Categories = file.Categories, Places = file.Places, Kind = Kind(file.Path.Value) };

    private static FileKind Kind(string path) => ImageExtensions.IsImage(path) ? FileKind.Image : VideoExtensions.IsVideo(path) ? FileKind.Video : FileKind.Other;

    // The IPC encoder writes every character outside printable ASCII, and a few inside it, as a six-byte escape, so this is an upper bound.
    private static int JsonBytes(string? text)
    {
        if (text is null) return 4;

        var bytes = 2;
        foreach (var character in text) bytes += character is >= ' ' and < (char)0x7F and not ('"' or '\\' or '<' or '>' or '&' or '\'' or '+' or '`') ? 1 : 6;

        return bytes;
    }
}
