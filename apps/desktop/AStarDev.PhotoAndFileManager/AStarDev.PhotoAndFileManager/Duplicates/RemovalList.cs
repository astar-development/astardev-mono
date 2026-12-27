using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.PhotoIndex;

namespace AStarDev.PhotoAndFileManager.Duplicates;

/// <summary>One file a review would remove: a duplicate with the photo kept in its place, or clutter from the clean-up review with no keeper.</summary>
/// <param name="Path">The photo's absolute path.</param>
/// <param name="Account">The account that holds it.</param>
/// <param name="Size">Its size in bytes.</param>
/// <param name="SetType">The kind of set it is a duplicate in, a <see cref="DuplicateKind"/>; or the kind of clutter it is, a <c>CleanupKind</c>.</param>
/// <param name="KeeperPath">The absolute path of the set's keeper; empty for clutter.</param>
/// <param name="Reason">Why the keeper is kept, a <see cref="KeeperReason"/>; or why it is clutter, a <c>CleanupReason</c>.</param>
internal sealed record RemovalEntry(string Path, string Account, long Size, string SetType, string KeeperPath, string Reason);

/// <summary>
/// Every photo but the keeper of each set the duplicate review lists, of every kind and ignoring the screen's filters, as CSV (RFC 4180) or JSON.
/// Making or saving the list never moves or deletes a photo; the list only names them.
/// </summary>
/// <param name="Entries">The photos to remove, each once.</param>
internal sealed record RemovalList(IReadOnlyList<RemovalEntry> Entries)
{
    private const int PageSize = 500;
    private const string CsvHeader = "Path,Account,Size,SetType,KeeperPath,Reason\r\n";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    /// <summary>How many photos the list names.</summary>
    public int Files => Entries.Count;

    /// <summary>How many bytes the photos take.</summary>
    public long Bytes => Entries.Sum(entry => entry.Size);

    /// <summary>The list for the sets the duplicate review lists: exact copies, similar photos and bursts, every account and folder, leaving out sets marked not duplicates.</summary>
    /// <param name="review">Reads the sets and their keepers.</param>
    /// <returns>The list; or why the photo index could not be read.</returns>
    public static async Task<Result<RemovalList, string>> ReadAsync(DuplicateReview review, CancellationToken cancellationToken)
    {
        var sets = new List<ReviewSet>();
        foreach (var kind in Enum.GetValues<DuplicateKind>())
        {
            ReviewSet? after = null;
            while (true)
            {
                var page = await review.PageAsync(kind, new ReviewFilter(), after, PageSize, cancellationToken);
                if (page is Fail<IReadOnlyList<ReviewSet>, string> failed) return failed.Error;

                var read = ((Ok<IReadOnlyList<ReviewSet>, string>)page).Value;
                sets.AddRange(read);
                if (read.Count < PageSize) break;

                after = read[^1];
            }
        }

        return From(sets);
    }

    /// <summary>
    /// The list for <paramref name="sets"/>: every photo but each set's keeper, leaving out sets marked not duplicates.
    /// A photo that any set keeps is never listed, so removing the whole list leaves every set its keeper; a photo in more than one set is listed once, for the first.
    /// </summary>
    /// <param name="sets">The sets, in the order to list them.</param>
    public static RemovalList From(IReadOnlyList<ReviewSet> sets)
    {
        var kept = sets.Select(set => set.Keeper.ItemId).ToHashSet();
        var listed = new HashSet<Guid>();

        return new(
        [
            .. sets.Where(set => !set.NotDuplicates)
                .SelectMany(set => set.Photos.Where(photo => !kept.Contains(photo.ItemId) && listed.Add(photo.ItemId))
                    .Select(photo => new RemovalEntry(PathOf(photo), photo.AccountName, photo.Size, set.Kind.ToString(), PathOf(set.Keeper), set.Reason.ToString())))
        ]);
    }

    /// <summary>The list as CSV: a header, then one CRLF-ended row per photo; fields with a comma, quote or line break are quoted, their quotes doubled.</summary>
    public string ToCsv()
    {
        var csv = new StringBuilder(CsvHeader);
        foreach (var entry in Entries)
        {
            _ = csv.AppendJoin(',', Field(entry.Path), Field(entry.Account), entry.Size.ToString(CultureInfo.InvariantCulture), entry.SetType, Field(entry.KeeperPath), entry.Reason)
                .Append("\r\n");
        }

        return csv.ToString();
    }

    /// <summary>The list as an indented JSON array of objects with camel-case names; the set type and reason are written as their names.</summary>
    public string ToJson() => JsonSerializer.Serialize(Entries, Json);

    /// <summary>Writes the list to <paramref name="path"/>: JSON when it ends in <c>.json</c>, ignoring case, else CSV. Overwrites the file if it exists.</summary>
    /// <param name="path">The file to write.</param>
    /// <returns><see cref="Unit"/>; or why the file could not be written.</returns>
    public Task<Result<Unit, string>> SaveAsync(string path, CancellationToken cancellationToken)
        => Try.RunAsync(async token =>
        {
            var text = path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? ToJson() : ToCsv();
            await File.WriteAllTextAsync(path, text, token);

            return Unit.Instance;
        }, cancellationToken).ToResultAsync(exception => exception.Message);

    private static string PathOf(Photo photo) => photo.LocalPath ?? photo.RelativePath;

    private static string Field(string value)
        => value.AsSpan().IndexOfAny(",\"\r\n") < 0 ? value : $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
}
