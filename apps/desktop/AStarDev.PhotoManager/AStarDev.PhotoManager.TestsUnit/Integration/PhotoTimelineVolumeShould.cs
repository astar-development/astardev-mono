using System.Diagnostics;
using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.TestsUnit.PhotoIndex;
using AStarDev.PhotoManager.Timeline;
using Microsoft.Data.Sqlite;

namespace AStarDev.PhotoManager.TestsUnit.Integration;

[Collection(LargePhotoIndexCollection.Name)]
public sealed class PhotoTimelineVolumeShould : IDisposable
{
    private const int Photos = 500_000;

    // One photo every 30 minutes back from the start, so about 28 years; every 20th has only a fallback date, and every 1000th of those (which are all among them) none.
    private static readonly DateTime Newest = new(2026, 12, 1, 12, 0, 0);

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly List<Guid> accounts = [.. Enumerable.Range(0, 4).Select(_ => Guid.NewGuid())];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task count_and_page_half_a_million_photos_by_date()
    {
        await SeedAsync();
        var timeline = new PhotoTimeline(temporary.Database, TimeProvider.System);
        var everything = new TimelineFilter();
        var lines = new List<string>();

        foreach (var level in Enum.GetValues<TimelineLevel>())
        {
            var buckets = await TimedAsync($"{level} buckets", lines, () => timeline.BucketsAsync(level, everything, Token));
            buckets.Sum(bucket => bucket.Count).ShouldBe(Photos - (Photos / 20));
        }

        _ = await TimedAsync("account day buckets", lines, () => timeline.BucketsAsync(TimelineLevel.Day, new TimelineFilter(accounts[1]), Token));
        _ = await TimedAsync("favourite day buckets", lines, () => timeline.BucketsAsync(TimelineLevel.Day, new TimelineFilter(FavouritesOnly: true), Token));
        (await TimedAsync("undated count", lines, () => timeline.UndatedCountAsync(everything, Token))).ShouldBe(Photos / 20);
        var first = await TimedAsync("first page", lines, () => timeline.PageAsync(new TimelineRange(), null, 200, everything, Token));
        var middle = new DateTime(2012, 6, 15);
        var jumped = await TimedAsync("page from 2012-06-15", lines, () => timeline.PageAsync(new TimelineRange(Before: middle), null, 200, everything, Token));
        _ = await TimedAsync("next page", lines, () => timeline.PageAsync(new TimelineRange(Before: middle), TimelineCursor.After(jumped[^1].Photo), 200, everything, Token));
        _ = await TimedAsync("account page from 2012-06-15", lines, () => timeline.PageAsync(new TimelineRange(Before: middle), null, 200, new TimelineFilter(accounts[2], HideNeverShown: true), Token));

        TestContext.Current.TestOutputHelper?.WriteLine(string.Join(Environment.NewLine, lines));
        first.Count.ShouldBe(200);
        first[0].Photo.TimelineDate.ShouldBe(Newest);
        jumped.ShouldAllBe(photo => photo.Photo.TimelineDate < middle);
    }

    public void Dispose() => temporary.Dispose();

    private static async Task<T> TimedAsync<T>(string what, List<string> lines, Func<Task<Result<T, string>>> run)
    {
        var watch = Stopwatch.StartNew();
        var result = (await run()).ShouldBeOfType<Ok<T, string>>().Value;
        lines.Add($"{what}: {watch.ElapsedMilliseconds} ms");

        return result;
    }

    private async Task SeedAsync()
    {
        var database = await temporary.MigratedAsync();
        await using var connection = new SqliteConnection($"Data Source={database.Path}");
        await connection.OpenAsync(Token);
        await LargePhotoIndexCollection.LeaveSearchTableEmptyAsync(connection, Token);
        await using var transaction = connection.BeginTransaction();
        await using var insert = connection.CreateCommand();
        insert.CommandText = """
            INSERT INTO Photos (ItemId, AccountId, AccountName, RelativePath, Size, ModifiedUtc, FirstSeenUtc, TermIds, Categories, Places, ListedInRun, MetadataState, PerceptualHashState, PairsFound,
                                DateTaken, DateTakenEstimated)
            VALUES ($item, $account, 'Account', $relative, 1000, 0, 0, '[]', '[]', '[]', 1, 'Done', 'Pending', 0, $taken, $estimated)
            """;
        var parameters = new[] { "$item", "$account", "$relative", "$taken", "$estimated" }.Select(name => insert.Parameters.Add(new SqliteParameter { ParameterName = name })).ToArray();
        await using var mark = connection.CreateCommand();
        mark.CommandText = "INSERT INTO PhotoMarks (ItemId, Favourite, NeverShow) VALUES ($item, $favourite, $never)";
        var marks = new[] { "$item", "$favourite", "$never" }.Select(name => mark.Parameters.Add(new SqliteParameter { ParameterName = name })).ToArray();
        for (var photo = 0; photo < Photos; photo++)
        {
            var item = Guid.NewGuid().ToString().ToUpperInvariant();
            var taken = photo % 1000 == 999 ? null : Newest.AddMinutes(-30 * photo).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            object?[] values = [item, accounts[photo % 4].ToString().ToUpperInvariant(), $"Pictures/IMG_{photo:D7}.jpg", taken, taken is null ? null : photo % 20 == 19 ? 1 : 0];
            for (var index = 0; index < values.Length; index++) parameters[index].Value = values[index] ?? DBNull.Value;
            _ = await insert.ExecuteNonQueryAsync(Token);
            if (photo % 50 != 0) continue;

            (marks[0].Value, marks[1].Value, marks[2].Value) = (item, photo % 100 == 0 ? 1 : 0, photo % 100 == 50 ? 1 : 0);
            _ = await mark.ExecuteNonQueryAsync(Token);
        }

        await transaction.CommitAsync(Token);
    }
}
