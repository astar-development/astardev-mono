using System.Collections.Concurrent;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Duplicates;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Duplicates;

public sealed class SimilarPhotosShould : IDisposable
{
    private static readonly Guid Ada = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid Bob = Guid.Parse("00000000-0000-0000-0000-00000000000b");
    private static readonly DateTime Noon = new(2026, 6, 1, 12, 0, 0);

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly string folder = Directory.CreateTempSubdirectory("similar-photos-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task group_a_resized_copy_with_its_original()
    {
        using var scene = SyntheticPhotos.Scene(1, 1600, 1200);
        var original = SyntheticPhotos.Jpeg(scene, 92);
        var first = await SeedFileAsync("original.jpg", original);
        var copy = await SeedFileAsync("resized.jpg", SyntheticPhotos.ResizedJpeg(original, 640, 480, 55));
        _ = await SeedFileAsync("unrelated.jpg", Jpeg(2));

        await RefreshAsync();

        var set = (await PageAsync(SimilarKind.Similar, null, 10)).ShouldHaveSingleItem();
        set.Photos.Select(photo => photo.ItemId).ShouldBe([first.ItemId, copy.ItemId], ignoreOrder: true);
        set.Key.WastedBytes.ShouldBe(Math.Min(first.Size, copy.Size));
        (await PageAsync(SimilarKind.Burst, null, 10)).ShouldBeEmpty();
    }

    [Fact]
    public async Task group_an_edited_copy_with_its_original()
    {
        var original = Jpeg(3);
        var first = await SeedFileAsync("original.jpg", original);
        var edited = await SeedFileAsync("edited.jpg", SyntheticPhotos.EditedJpeg(original, 80));

        await RefreshAsync();

        TestContext.Current.TestOutputHelper?.WriteLine($"edited copy pHash distance {PerceptualHash.Distance(first.PHash!.Value, edited.PHash!.Value)}");
        (await PageAsync(SimilarKind.Similar, null, 10)).ShouldHaveSingleItem().Photos.Select(photo => photo.ItemId).ShouldBe([first.ItemId, edited.ItemId], ignoreOrder: true);
    }

    [Fact]
    public async Task group_the_five_shots_of_a_burst_as_one_burst_not_as_similar_photos()
    {
        var shots = new List<Photo>();
        for (var shot = 0; shot < 5; shot++)
        {
            using var bitmap = SyntheticPhotos.BurstShot(4, shot, 1600, 1200);
            shots.Add(await SeedFileAsync($"burst-{shot}.jpg", SyntheticPhotos.Jpeg(bitmap, 90), camera: ("Canon", "EOS R6"), taken: Noon.AddSeconds(shot)));
        }

        await RefreshAsync();

        var distances = shots.Zip(shots.Skip(1), (first, second) => PerceptualHash.Distance(first.PHash!.Value, second.PHash!.Value)).ToList();
        TestContext.Current.TestOutputHelper?.WriteLine($"burst neighbour pHash distances {string.Join(",", distances)}; first to last {PerceptualHash.Distance(shots[0].PHash!.Value, shots[^1].PHash!.Value)}");
        PerceptualHash.Distance(shots[0].PHash!.Value, shots[^1].PHash!.Value).ShouldBeGreaterThan(PerceptualHash.DefaultSimilarityThreshold);
        var burst = (await PageAsync(SimilarKind.Burst, null, 10)).ShouldHaveSingleItem();
        burst.Photos.Select(photo => photo.ItemId).ShouldBe(shots.Select(shot => shot.ItemId));
        burst.Key.WastedBytes.ShouldBe(shots.Sum(shot => shot.Size) - shots.Max(shot => shot.Size));
        (await PageAsync(SimilarKind.Similar, null, 10)).ShouldBeEmpty();
    }

    [Fact]
    public async Task not_group_different_photos_taken_a_second_apart_by_different_cameras()
    {
        _ = await SeedFileAsync("canon.jpg", Jpeg(5), camera: ("Canon", "EOS R6"), taken: Noon);
        _ = await SeedFileAsync("nikon.jpg", Jpeg(6), camera: ("Nikon", "Z6"), taken: Noon.AddSeconds(1));

        await RefreshAsync();

        (await PageAsync(SimilarKind.Similar, null, 10)).ShouldBeEmpty();
        (await PageAsync(SimilarKind.Burst, null, 10)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null, "EOS R6")]
    [InlineData("Canon", null)]
    [InlineData("", "")]
    public async Task never_count_a_pair_without_a_camera_make_and_model_as_a_burst(string? make, string? model)
    {
        _ = await SeedAsync("/photos/a.jpg", 0b1111_1111_1111, camera: (make, model), taken: Noon);
        _ = await SeedAsync("/photos/b.jpg", 0, camera: (make, model), taken: Noon.AddSeconds(1));
        _ = await SeedAsync("/photos/c.jpg", 0b1111_1111_1111L << 20, camera: ("Canon", "EOS R6"), taken: Noon);
        _ = await SeedAsync("/photos/d.jpg", 0, camera: ("Canon", "EOS R6"), taken: Noon.AddSeconds(1));

        await RefreshAsync();

        (await PageAsync(SimilarKind.Burst, null, 10)).ShouldHaveSingleItem().Photos.Select(photo => photo.LocalPath).ShouldBe(["/photos/c.jpg", "/photos/d.jpg"]);
    }

    [Fact]
    public async Task count_shots_only_within_the_burst_window_and_with_dates_read_from_the_photo()
    {
        _ = await SeedAsync("/photos/a.jpg", 0, camera: ("Canon", "EOS R6"), taken: Noon);
        _ = await SeedAsync("/photos/b.jpg", 0b1111_1111_1111, camera: ("Canon", "EOS R6"), taken: Noon.AddSeconds(4));
        _ = await SeedAsync("/photos/c.jpg", 0b1111_1111_1111L << 30, camera: ("Canon", "EOS R6"), taken: Noon.AddSeconds(1), estimated: true);

        await RefreshAsync();

        (await PageAsync(SimilarKind.Burst, null, 10)).ShouldBeEmpty();
    }

    [Fact]
    public async Task show_exact_duplicates_once_and_never_as_a_set_of_their_own()
    {
        _ = await SeedAsync("/home/ada/a.jpg", 0, size: 100, localHash: "hash-a");
        _ = await SeedAsync("/home/bob/a.jpg", 0, size: 100, localHash: "hash-a", account: Bob);
        _ = await SeedAsync("/home/ada/a.jpg", 0, size: 100, localHash: "hash-a", relativePath: "a.jpg through a second job");
        var near = await SeedAsync("/home/ada/b.jpg", 0b111, size: 60, localHash: "hash-b");
        _ = await SeedAsync("/home/ada/c.jpg", 0xFFFFL << 32, size: 300, localHash: "hash-c");
        _ = await SeedAsync("/home/bob/c.jpg", 0xFFFFL << 32, size: 300, localHash: "hash-c", account: Bob);

        await RefreshAsync();

        var set = (await PageAsync(SimilarKind.Similar, null, 10)).ShouldHaveSingleItem();
        set.Photos.Select(photo => photo.LocalPath).ShouldBe(["/home/ada/a.jpg", "/home/ada/b.jpg"]);
        set.Photos[1].ItemId.ShouldBe(near.ItemId);
        set.Key.WastedBytes.ShouldBe(60);
        (await TotalsAsync(SimilarKind.Similar)).ShouldBe(new SimilarTotals(1, 1, 60, 0));
    }

    [Fact]
    public async Task order_sets_by_wasted_space_and_page_them()
    {
        // Four bases 32 bits apart; each set's photos differ from their base in the lowest bits.
        long Base(int block) => unchecked((long)(0xFFFFUL << (16 * block)));
        _ = await SeedAsync("/p/small-1.jpg", Base(0), size: 10);
        _ = await SeedAsync("/p/small-2.jpg", Base(0) ^ 0b1, size: 10);
        _ = await SeedAsync("/p/small-3.jpg", Base(0) ^ 0b11, size: 10);
        _ = await SeedAsync("/p/large-1.jpg", Base(1), size: 100);
        _ = await SeedAsync("/p/large-2.jpg", Base(1) ^ 0b1, size: 50);
        _ = await SeedAsync("/p/tie-a-1.jpg", Base(2), size: 30);
        _ = await SeedAsync("/p/tie-a-2.jpg", Base(2) ^ 0b1, size: 30);
        _ = await SeedAsync("/p/tie-b-1.jpg", Base(3), size: 30);
        _ = await SeedAsync("/p/tie-b-2.jpg", Base(3) ^ 0b1, size: 30);
        _ = await SeedAsync("/p/alone.jpg", 0x5555_5555_5555_5555, size: 1000);
        _ = await SeedAsync("/p/not-hashed.jpg", null, size: 1000);

        await RefreshAsync();

        var first = await PageAsync(SimilarKind.Similar, null, 2);
        var second = await PageAsync(SimilarKind.Similar, first[^1].Key, 2);
        var all = first.Concat(second).ToList();
        all.Select(set => set.Key.WastedBytes).ShouldBe([50L, 30L, 30L, 20L]);
        all.Select(set => set.Key.FirstItemId).Skip(1).Take(2).ShouldBeInOrder();
        all.Last().Photos.Count.ShouldBe(3);
        (await PageAsync(SimilarKind.Similar, second[^1].Key, 2)).ShouldBeEmpty();
        (await TotalsAsync(SimilarKind.Similar)).ShouldBe(new SimilarTotals(4, 5, 130, 1));
    }

    [Fact]
    public async Task check_only_new_and_changed_photos_when_refreshed_again()
    {
        var first = await SeedAsync("/p/a.jpg", 0);
        var second = await SeedAsync("/p/b.jpg", 0b11);
        var similar = new SimilarPhotos(temporary.Database);
        (await similar.RefreshAsync(Token)).ShouldBe(new SimilarityRefresh(2, 1));
        (await similar.RefreshAsync(Token)).ShouldBe(new SimilarityRefresh(0, 0));

        var third = await SeedAsync("/p/c.jpg", 0b111);
        (await similar.RefreshAsync(Token)).ShouldBe(new SimilarityRefresh(1, 2));
        await using (var context = temporary.Database.CreateContext()) (await context.SimilarPairs.CountAsync(Token)).ShouldBe(2);
        (await PageAsync(SimilarKind.Similar, null, 10)).ShouldHaveSingleItem().Photos.Count.ShouldBe(3);

        await UpdateAsync(second.ItemId, photo => (photo.PHash, photo.PairsFound) = (unchecked((long)0xFFFF_FFFF_FFFF_0000), false));
        (await similar.RefreshAsync(Token)).ShouldBe(new SimilarityRefresh(1, 1));
        (await PageAsync(SimilarKind.Similar, null, 10)).ShouldHaveSingleItem().Photos.Select(photo => photo.ItemId).ShouldBe([first.ItemId, third.ItemId], ignoreOrder: true);

        await using (var context = temporary.Database.CreateContext()) _ = await context.Photos.Where(photo => photo.ItemId == third.ItemId).ExecuteDeleteAsync(Token);
        (await similar.RefreshAsync(Token)).ShouldBe(new SimilarityRefresh(0, 0));
        (await PageAsync(SimilarKind.Similar, null, 10)).ShouldBeEmpty();
        await using (var context = temporary.Database.CreateContext()) (await context.SimilarPairs.CountAsync(Token)).ShouldBe(0);
    }

    [Fact]
    public async Task store_only_a_spanning_tree_for_a_dense_group_without_changing_its_sets()
    {
        const int photos = 600;
        for (var photo = 0; photo < photos; photo++)
        {
            _ = await SeedAsync($"/photos/dense-{photo:D4}.jpg", 0, size: photo + 1);
        }

        var refresh = (await new SimilarPhotos(temporary.Database).RefreshAsync(Token))
            .ShouldBeOfType<Ok<SimilarityRefresh, string>>().Value;

        refresh.Pairs.ShouldBe((long)photos * (photos - 1) / 2);
        await using (var context = temporary.Database.CreateContext()) (await context.SimilarPairs.CountAsync(Token)).ShouldBe(photos - 1);
        (await TotalsAsync(SimilarKind.Similar)).ShouldBe(new SimilarTotals(1, photos - 1, (long)(photos - 1) * photos / 2, 0));
    }

    [Fact]
    public async Task log_each_refresh_phase_with_elapsed_time_and_safe_counts()
    {
        var logs = new CapturingLoggerProvider();
        using var loggerFactory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(logs));
        var database = await temporary.MigratedAsync();
        _ = await SeedAsync("/photos/a.jpg", 0);
        _ = await SeedAsync("/photos/b.jpg", 0b11);

        var result = await new SimilarPhotos(database, loggerFactory.CreateLogger<SimilarPhotos>()).RefreshAsync(Token);

        result.ShouldBeOfType<Ok<SimilarityRefresh, string>>();
        logs.Records.ShouldContain(record => record.Level == LogLevel.Debug
            && record.Message.Contains("phase started", StringComparison.OrdinalIgnoreCase)
            && record.Message.Contains("find pairs", StringComparison.Ordinal));
        logs.Records.ShouldContain(record => record.Level == LogLevel.Information
            && record.Message.Contains("phase completed", StringComparison.OrdinalIgnoreCase)
            && record.Message.Contains("find pairs", StringComparison.Ordinal)
            && record.Message.Contains("duration", StringComparison.OrdinalIgnoreCase)
            && record.Message.Contains("photos 2", StringComparison.Ordinal)
            && record.Message.Contains("hashed 2", StringComparison.Ordinal)
            && record.Message.Contains("stale 2", StringComparison.Ordinal)
            && record.Message.Contains("pairs 1", StringComparison.Ordinal));
        logs.Records.ShouldContain(record => record.Level == LogLevel.Information
            && record.Message.Contains("phase completed", StringComparison.OrdinalIgnoreCase)
            && record.Message.Contains("delete stale pairs", StringComparison.Ordinal)
            && record.Message.Contains("rows 0", StringComparison.Ordinal));
        logs.Records.ShouldNotContain(record => record.Message.Contains("/photos/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task keep_its_settings_in_the_photo_database_and_pair_every_photo_again_when_they_change()
    {
        _ = await SeedAsync("/p/a.jpg", 0);
        _ = await SeedAsync("/p/b.jpg", 0b11_1111);
        var similar = new SimilarPhotos(temporary.Database);
        (await similar.SettingsAsync(Token)).ShouldBe(Ok(new SimilaritySettings(PerceptualHash.DefaultSimilarityThreshold, 16, 3)));
        await RefreshAsync();
        (await PageAsync(SimilarKind.Similar, null, 10)).ShouldHaveSingleItem();

        var stricter = new SimilaritySettings(4, 12, 2);
        (await similar.SaveSettingsAsync(stricter, Token)).ShouldBe(Ok(stricter));

        (await new SimilarPhotos(temporary.Database).SettingsAsync(Token)).ShouldBe(Ok(stricter));
        (await similar.RefreshAsync(Token)).ShouldBe(new SimilarityRefresh(2, 0));
        (await PageAsync(SimilarKind.Similar, null, 10)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(-1, 16, 3)]
    [InlineData(HammingIndex.MaxDistance + 1, 16, 3)]
    [InlineData(8, 65, 3)]
    [InlineData(8, 16, -1)]
    public async Task refuse_settings_out_of_range(int threshold, int burstThreshold, int burstSeconds)
    {
        var similar = new SimilarPhotos(temporary.Database);

        (await similar.SaveSettingsAsync(new SimilaritySettings(threshold, burstThreshold, burstSeconds), Token)).ShouldBeOfType<Fail<SimilaritySettings, string>>();

        (await similar.SettingsAsync(Token)).ShouldBe(Ok(SimilaritySettings.Default));
    }

    public void Dispose()
    {
        temporary.Dispose();
        Directory.Delete(folder, true);
    }

    private static Result<SimilaritySettings, string> Ok(SimilaritySettings settings) => settings;

    private static byte[] Jpeg(int seed)
    {
        using var bitmap = SyntheticPhotos.Scene(seed, 1600, 1200);

        return SyntheticPhotos.Jpeg(bitmap, 92);
    }

    private async Task RefreshAsync() => (await new SimilarPhotos(temporary.Database).RefreshAsync(Token)).ShouldBeOfType<Ok<SimilarityRefresh, string>>();

    private async Task<List<SimilarSet>> PageAsync(SimilarKind kind, SimilarSetKey? after, int take)
        => (await new SimilarPhotos(temporary.Database).PageAsync(kind, after, take, Token)).ShouldBeOfType<Ok<IReadOnlyList<SimilarSet>, string>>().Value.ToList();

    private async Task<SimilarTotals> TotalsAsync(SimilarKind kind)
        => (await new SimilarPhotos(temporary.Database).TotalsAsync(kind, Token)).ShouldBeOfType<Ok<SimilarTotals, string>>().Value;

    private async Task UpdateAsync(Guid itemId, Action<Photo> change)
    {
        await using var context = temporary.Database.CreateContext();
        change(await context.Photos.SingleAsync(photo => photo.ItemId == itemId, Token));
        _ = await context.SaveChangesAsync(Token);
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public ConcurrentQueue<(LogLevel Level, string Message)> Records { get; } = new();

        public ILogger CreateLogger(string categoryName) => new CapturingLogger(Records);

        public void Dispose()
        {
        }

        private sealed class CapturingLogger(ConcurrentQueue<(LogLevel Level, string Message)> records) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
                => records.Enqueue((logLevel, formatter(state, exception)));
        }
    }

    private async Task<Photo> SeedFileAsync(string name, byte[] jpeg, (string?, string?)? camera = null, DateTime? taken = null)
    {
        var path = SyntheticPhotos.Save(Path.Combine(folder, name), jpeg);
        var hashes = PerceptualHash.Compute(path, null).ShouldBeOfType<Ok<PerceptualHashes, PhotoNotProcessed>>().Value;

        return await SeedAsync(path, hashes.PHash, jpeg.Length, name, camera: camera, taken: taken);
    }

    private async Task<Photo> SeedAsync(
        string localPath,
        long? pHash,
        long size = 100,
        string? localHash = null,
        Guid? account = null,
        string? relativePath = null,
        (string? Make, string? Model)? camera = null,
        DateTime? taken = null,
        bool estimated = false)
    {
        var database = await temporary.MigratedAsync();
        var photo = new Photo
        {
            ItemId = Guid.NewGuid(),
            AccountId = account ?? Ada,
            AccountName = account == Bob ? "Bob" : "Ada",
            RelativePath = relativePath ?? Path.GetFileName(localPath),
            LocalPath = localPath,
            Size = size,
            LocalHash = localHash ?? $"hash-of-{localPath}",
            ModifiedUtc = new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero),
            FirstSeenUtc = new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero),
            DateTaken = taken,
            DateTakenEstimated = taken is null ? null : estimated,
            CameraMake = camera?.Make,
            CameraModel = camera?.Model,
            MetadataState = ProcessingState.Done,
            PerceptualHashState = pHash is null ? ProcessingState.Pending : ProcessingState.Done,
            PHash = pHash,
            DHash = pHash,
            HashVersion = pHash is null ? null : PerceptualHash.Version
        };
        await using var context = database.CreateContext();
        _ = context.Photos.Add(photo);
        _ = await context.SaveChangesAsync(Token);

        return photo;
    }
}
