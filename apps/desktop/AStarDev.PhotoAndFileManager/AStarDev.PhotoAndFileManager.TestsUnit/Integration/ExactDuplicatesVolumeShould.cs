using System.Diagnostics;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Duplicates;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Microsoft.Data.Sqlite;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Integration;

/// <summary>Runs the large photo index tests on their own, so they neither slow down nor are slowed down by the rest.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class LargePhotoIndexCollection
{
    /// <summary>The collection's name.</summary>
    public const string Name = "Large photo index";

    /// <summary>Stops added photos going into the search table, which these tests do not read; filling it takes two minutes for half a million photos.</summary>
    /// <param name="connection">An open connection to the photo index.</param>
    /// <param name="cancellationToken">Stops the change.</param>
    public static async Task LeaveSearchTableEmptyAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var drop = connection.CreateCommand();
        drop.CommandText = "DROP TRIGGER FileSearch_FileAdded";
        _ = await drop.ExecuteNonQueryAsync(cancellationToken);
    }
}

[Collection(LargePhotoIndexCollection.Name)]
[Trait("Speed", "Slow")]
public sealed class ExactDuplicatesVolumeShould : IDisposable
{
    private const int Photos = 500_000;

    // Every 50th photo copies the one before it (every 200th of those in another account), and every 100th is not hashed yet.
    private const int Sets = Photos / 50;
    private const int NotHashed = Photos / 100;

    private readonly TemporaryPhotoDatabase temporary = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task total_and_page_the_sets_of_half_a_million_photos()
    {
        var seeding = Stopwatch.StartNew();
        await SeedAsync();
        seeding.Stop();
        var duplicates = new ExactDuplicates(temporary.Database);

        var totalling = Stopwatch.StartNew();
        var totals = (await duplicates.TotalsAsync(Token)).ShouldBeOfType<Ok<ExactDuplicateTotals, string>>().Value;
        totalling.Stop();
        var paging = Stopwatch.StartNew();
        var first = (await duplicates.PageAsync(null, 100, Token)).ShouldBeOfType<Ok<IReadOnlyList<ExactDuplicateSet>, string>>().Value;
        paging.Stop();
        var walking = Stopwatch.StartNew();
        var all = first.ToList();
        while ((await duplicates.PageAsync(all[^1].Key, 1000, Token)).ShouldBeOfType<Ok<IReadOnlyList<ExactDuplicateSet>, string>>().Value is { Count: > 0 } page) all.AddRange(page);
        walking.Stop();
        // What the review screen reads when it opens: its own totals and the copies other sets keep.
        var reviewing = Stopwatch.StartNew();
        var review = new DuplicateReview(temporary.Database, duplicates, new SimilarPhotos(temporary.Database));
        (await review.TotalsAsync(DuplicateKind.Exact, new ReviewFilter(), Token)).ShouldBeOfType<Ok<ReviewTotals, string>>().Value.Sets.ShouldBe(Sets);
        _ = (await review.KeptPathsAsync(Token)).ShouldBeOfType<Ok<IReadOnlySet<string>, string>>();
        reviewing.Stop();

        TestContext.Current.TestOutputHelper?.WriteLine($"{Photos} photos seeded in {seeding.Elapsed.TotalSeconds:F1} s; totals in {totalling.ElapsedMilliseconds} ms; "
            + $"first page of 100 sets in {paging.ElapsedMilliseconds} ms; all {all.Count} sets in pages of 1000 in {walking.Elapsed.TotalSeconds:F1} s; "
            + $"review totals and kept copies in {reviewing.ElapsedMilliseconds} ms.");
        totals.Sets.ShouldBe(Sets);
        totals.RedundantCopies.ShouldBe(Sets);
        totals.NotHashed.ShouldBe(NotHashed);
        all.Count.ShouldBe(Sets);
        all.ShouldAllBe(set => set.Copies == 2);
        all.Select(set => set.Key.WastedBytes).ShouldBeInOrder(SortDirection.Descending);
        all.Count(set => set.SpansAccounts).ShouldBe(Sets / 200);
    }

    public void Dispose() => temporary.Dispose();

    private async Task SeedAsync()
    {
        var database = await temporary.MigratedAsync();
        var accounts = Enumerable.Range(1, 4).Select(number => (Id: Guid.NewGuid().ToString().ToUpperInvariant(), Name: $"Account {number}")).ToArray();
        var random = new Random(637);
        await using var connection = new SqliteConnection($"Data Source={database.Path}");
        await connection.OpenAsync(Token);
        await LargePhotoIndexCollection.LeaveSearchTableEmptyAsync(connection, Token);
        await using var transaction = connection.BeginTransaction();
        await using var insert = connection.CreateCommand();
        insert.CommandText = """
            INSERT INTO Photos (ItemId, AccountId, AccountName, RelativePath, LocalPath, Size, LocalHash, ModifiedUtc, FirstSeenUtc, ListedInRun, MetadataState, PerceptualHashState, PairsFound)
            VALUES ($item, $account, $name, $relative, $local, $size, $hash, 0, 0, 1, 'Pending', 'Pending', 0)
            """;
        var parameters = new[] { "$item", "$account", "$name", "$relative", "$local", "$size", "$hash" }.Select(name => insert.Parameters.Add(new SqliteParameter { ParameterName = name })).ToArray();
        var (size, hash) = (0L, string.Empty);
        for (var photo = 0; photo < Photos; photo++)
        {
            var copy = photo % 50 == 49;
            if (!copy) (size, hash) = (random.NextInt64(500_000, 12_000_000), $"hash-{photo:D7}");

            var account = accounts[copy && photo % 10_000 == 9_999 ? (photo / 50 + 1) % 4 : photo / 50 % 4];
            var relative = $"Pictures/{photo / 1000:D3}/IMG_{photo:D7}.jpg";
            object?[] values = [Guid.NewGuid().ToString().ToUpperInvariant(), account.Id, account.Name, relative, $"/home/user/{account.Name}/{relative}", size, photo % 100 == 0 ? null : hash];
            for (var index = 0; index < values.Length; index++) parameters[index].Value = values[index] ?? DBNull.Value;
            _ = await insert.ExecuteNonQueryAsync(Token);
        }

        await transaction.CommitAsync(Token);
    }
}
