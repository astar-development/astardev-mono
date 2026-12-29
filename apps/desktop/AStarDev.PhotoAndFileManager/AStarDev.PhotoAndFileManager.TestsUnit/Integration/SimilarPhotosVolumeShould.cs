using System.Diagnostics;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Duplicates;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Microsoft.Data.Sqlite;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Integration;

[Collection(LargePhotoIndexCollection.Name)]
[Trait("Speed", "Slow")]
public sealed class SimilarPhotosVolumeShould : IDisposable
{
    private const int Photos = 500_000;

    // Every 50th photo is a near copy of the one before (1 to 8 bits flipped); every 1000th starts a 5-shot burst, each shot 10 bits from the one before, a second apart.
    private const int NearCopies = Photos / 50;
    private const int Bursts = Photos / 1000;
    private const int Changed = 1000;

    private readonly TemporaryPhotoDatabase temporary = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task pair_half_a_million_hashes_then_only_the_changed_ones()
    {
        var seeding = Stopwatch.StartNew();
        await SeedAsync();
        seeding.Stop();
        var similar = new SimilarPhotos(temporary.Database);

        var full = Stopwatch.StartNew();
        var first = (await similar.RefreshAsync(Token)).ShouldBeOfType<Ok<SimilarityRefresh, string>>().Value;
        full.Stop();
        await MarkChangedAsync();
        var incremental = Stopwatch.StartNew();
        var again = (await similar.RefreshAsync(Token)).ShouldBeOfType<Ok<SimilarityRefresh, string>>().Value;
        incremental.Stop();
        var totalling = Stopwatch.StartNew();
        var totals = (await similar.TotalsAsync(SimilarKind.Similar, Token)).ShouldBeOfType<Ok<SimilarTotals, string>>().Value;
        totalling.Stop();
        var paging = Stopwatch.StartNew();
        var page = (await similar.PageAsync(SimilarKind.Similar, null, 100, Token)).ShouldBeOfType<Ok<IReadOnlyList<SimilarSet>, string>>().Value;
        paging.Stop();
        var bursts = (await similar.TotalsAsync(SimilarKind.Burst, Token)).ShouldBeOfType<Ok<SimilarTotals, string>>().Value;

        TestContext.Current.TestOutputHelper?.WriteLine($"{Photos} hashes seeded in {seeding.Elapsed.TotalSeconds:F1} s; full refresh ({first.Checked} checked, {first.Pairs} pairs) in {full.Elapsed.TotalSeconds:F1} s; "
            + $"incremental refresh ({again.Checked} checked, {again.Pairs} pairs) in {incremental.ElapsedMilliseconds} ms; similar totals ({totals.Sets} sets) in {totalling.ElapsedMilliseconds} ms; "
            + $"first page of 100 in {paging.ElapsedMilliseconds} ms; {bursts.Sets} bursts.");
        first.Checked.ShouldBe(Photos);
        again.Checked.ShouldBe(Changed);

        // Random 64-bit hashes are within 8 bits of each other by chance about once in 3.6 billion pairs: a few dozen extra pairs in 125 billion.
        totals.Sets.ShouldBeInRange(NearCopies, NearCopies + 100);
        page.Count.ShouldBe(100);
        page.Select(set => set.Key.WastedBytes).ShouldBeInOrder(SortDirection.Descending);
        bursts.Sets.ShouldBe(Bursts);
        bursts.RedundantPhotos.ShouldBe(Bursts * 4);
    }

    public void Dispose() => temporary.Dispose();

    private async Task MarkChangedAsync()
    {
        await using var connection = new SqliteConnection($"Data Source={temporary.Database.Path}");
        await connection.OpenAsync(Token);
        await using var command = connection.CreateCommand();
        command.CommandText = $"UPDATE Photos SET PairsFound = 0 WHERE ItemId IN (SELECT ItemId FROM Photos ORDER BY RelativePath LIMIT {Changed})";
        _ = await command.ExecuteNonQueryAsync(Token);
    }

    private async Task SeedAsync()
    {
        var database = await temporary.MigratedAsync();
        var random = new Random(638);
        var start = new DateTime(2026, 1, 1, 8, 0, 0);
        await using var connection = new SqliteConnection($"Data Source={database.Path}");
        await connection.OpenAsync(Token);
        await LargePhotoIndexCollection.LeaveSearchTableEmptyAsync(connection, Token);
        await using var transaction = connection.BeginTransaction();
        await using var insert = connection.CreateCommand();
        insert.CommandText = """
            INSERT INTO Photos (ItemId, AccountId, AccountName, RelativePath, LocalPath, Size, LocalHash, ModifiedUtc, FirstSeenUtc, ListedInRun, MetadataState, PerceptualHashState,
                                PHash, DHash, HashVersion, CameraMake, CameraModel, DateTaken, DateTakenEstimated, PairsFound)
            VALUES ($item, 'A0000000-0000-0000-0000-000000000001', 'Ada', $relative, $local, $size, $hash, 0, 0, 1, 'Done', 'Done', $phash, $phash, 1, $make, $model, $taken, $estimated, 0)
            """;
        var parameters = new[] { "$item", "$relative", "$local", "$size", "$hash", "$phash", "$make", "$model", "$taken", "$estimated" }
            .Select(name => insert.Parameters.Add(new SqliteParameter { ParameterName = name })).ToArray();
        var previous = 0L;
        for (var photo = 0; photo < Photos; photo++)
        {
            var shot = photo % 1000;
            var burst = shot < 5;
            var pHash = photo % 50 == 49 ? Flip(previous, random.Next(1, 9), random) : burst && shot > 0 ? Flip(previous, 10, random) : random.NextInt64(long.MinValue, long.MaxValue);
            var relative = $"Pictures/{photo / 1000:D3}/IMG_{photo:D7}.jpg";
            object?[] values =
            [
                Guid.NewGuid().ToString().ToUpperInvariant(), relative, $"/home/user/{relative}", random.NextInt64(500_000, 12_000_000), $"hash-{photo:D7}", pHash,
                burst ? "Canon" : null, burst ? "EOS R6" : null, burst ? start.AddHours(photo / 1000).AddSeconds(shot).ToString("yyyy-MM-dd HH:mm:ss") : null, burst ? 0 : null
            ];
            for (var index = 0; index < values.Length; index++) parameters[index].Value = values[index] ?? DBNull.Value;
            _ = await insert.ExecuteNonQueryAsync(Token);
            previous = pHash;
        }

        await transaction.CommitAsync(Token);
    }

    private static long Flip(long hash, int bits, Random random)
    {
        foreach (var bit in Enumerable.Range(0, 64).OrderBy(_ => random.Next()).Take(bits)) hash ^= 1L << bit;

        return hash;
    }
}
