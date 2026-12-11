using Microsoft.Data.Sqlite;

namespace AStarDev.CloudSync.Daemon.TestsIntegration.TestSupport;

public sealed class LargeLibraryDatabaseShould : IDisposable
{
    private const int Images = 200;

    private readonly string folder = Path.Combine(Path.GetTempPath(), $"astardev-test-dbs-{Guid.NewGuid():N}");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task build_a_migrated_library_with_images_on_and_off_disk_and_linked_terms()
    {
        var path = await LargeLibraryDatabase.GetOrBuildAsync(Key(), Token);

        (await CountAsync(path, "SELECT COUNT(*) FROM FileSearch")).ShouldBe(Images);
        (await CountAsync(path, "SELECT COUNT(*) FROM Items WHERE NOT IsOnDisk")).ShouldBeGreaterThan(0);
        (await CountAsync(path, "SELECT COUNT(*) FROM ItemSnapshots WHERE SnapshotSource = 'Local' AND Hash IS NOT NULL")).ShouldBeGreaterThan(0);
        (await CountAsync(path, "SELECT COUNT(*) FROM FileLinks")).ShouldBeGreaterThan(0);
        (await CountAsync(path, $"SELECT COUNT(*) FROM __EFMigrationsHistory WHERE MigrationId = '{LargeLibraryDatabase.LatestMigrationId}'")).ShouldBe(1);
    }

    [Fact]
    public async Task reuse_the_cached_file_while_the_key_is_unchanged()
    {
        var first = await LargeLibraryDatabase.GetOrBuildAsync(Key(), Token);
        var written = File.GetLastWriteTimeUtc(first);

        var second = await LargeLibraryDatabase.GetOrBuildAsync(Key(), Token);

        second.ShouldBe(first);
        File.GetLastWriteTimeUtc(second).ShouldBe(written);
    }

    [Fact]
    public async Task build_a_new_file_when_the_migration_or_the_seeder_version_changes_and_delete_the_one_it_replaces()
    {
        var cached = await LargeLibraryDatabase.GetOrBuildAsync(Key(), Token);
        var unrelated = Path.Combine(folder, "notes.db");
        await File.WriteAllTextAsync(unrelated, "keep", Token);

        var newSeeder = await LargeLibraryDatabase.GetOrBuildAsync(Key() with { SeederVersion = Key().SeederVersion + 1 }, Token);
        File.Exists(cached).ShouldBeFalse();
        File.Exists(newSeeder).ShouldBeTrue();

        var newMigration = await LargeLibraryDatabase.GetOrBuildAsync(Key() with { MigrationId = "99990101000000_Later" }, Token);
        File.Exists(newSeeder).ShouldBeFalse();
        File.Exists(newMigration).ShouldBeTrue();
        File.Exists(unrelated).ShouldBeTrue();
        new[] { cached, newSeeder, newMigration }.Distinct().Count().ShouldBe(3);
    }

    [Fact]
    public async Task keep_a_cached_library_of_another_size()
    {
        var small = await LargeLibraryDatabase.GetOrBuildAsync(Key() with { ImageCount = 10 }, Token);

        await LargeLibraryDatabase.GetOrBuildAsync(Key() with { SeederVersion = Key().SeederVersion + 1 }, Token);

        File.Exists(small).ShouldBeTrue();
    }

    [Fact]
    public async Task give_each_test_its_own_copy()
    {
        await using var first = await LargeLibraryDatabase.CopyAsync(Key(), Path.Combine(folder, "first", "cloudsync.db"), Token);
        await using var second = await LargeLibraryDatabase.CopyAsync(Key(), Path.Combine(folder, "second", "cloudsync.db"), Token);

        await ExecuteAsync(first.Path, "DELETE FROM Items");

        (await CountAsync(first.Path, "SELECT COUNT(*) FROM Items")).ShouldBe(0);
        (await CountAsync(second.Path, "SELECT COUNT(*) FROM Items")).ShouldBe(Images);
        (await CountAsync(await LargeLibraryDatabase.GetOrBuildAsync(Key(), Token), "SELECT COUNT(*) FROM Items")).ShouldBe(Images);
    }

    [Fact]
    public async Task delete_a_copy_and_its_journal_files_when_the_test_ends_even_when_it_fails()
    {
        var path = Path.Combine(folder, "copy", "cloudsync.db");

        await Should.ThrowAsync<InvalidOperationException>(async () =>
        {
            await using var copy = await LargeLibraryDatabase.CopyAsync(Key(), path, Token);
            await File.WriteAllTextAsync($"{copy.Path}-wal", "wal", Token);
            await File.WriteAllTextAsync($"{copy.Path}-shm", "shm", Token);
            throw new InvalidOperationException("the test failed");
        });

        new[] { path, $"{path}-wal", $"{path}-shm" }.ShouldAllBe(file => !File.Exists(file));
    }

    [Fact]
    public void keep_the_cache_in_the_folder_the_environment_names_or_else_in_the_temp_folder()
    {
        LargeLibraryDatabase.Key(Images, _ => "/srv/test-dbs").CacheDirectory.ShouldBe("/srv/test-dbs");
        LargeLibraryDatabase.Key(Images, _ => null).CacheDirectory.ShouldBe(Path.Combine(Path.GetTempPath(), "astardev-test-dbs"));
        LargeLibraryDatabase.Key(Images, _ => "").CacheDirectory.ShouldBe(Path.Combine(Path.GetTempPath(), "astardev-test-dbs"));
        LargeLibraryDatabase.CacheVariable.ShouldBe("ASTARDEV_TEST_DB_CACHE");
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }

    private LargeLibraryKey Key() => LargeLibraryDatabase.Key(Images) with { CacheDirectory = folder };

    private static async Task<long> CountAsync(string path, string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        await connection.OpenAsync(Token);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        return (long)(await command.ExecuteScalarAsync(Token))!;
    }

    private static async Task ExecuteAsync(string path, string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        await connection.OpenAsync(Token);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(Token);
    }
}
