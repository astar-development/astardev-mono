using AStarDev.CloudSync.Daemon;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification.Copying;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Integration;

/// <summary>Copies from a CloudSync database made before classification moved, updated by CloudSync's own migrations and served by the daemon's own queries over a real socket.</summary>
public sealed class CopyFromCloudSyncDatabaseShould : IAsyncLifetime
{
    private const string LastMigrationWithClassification = "AddFileSearchPath";
    private const string DropByHand = "DROP TABLE FileLinks; DROP TABLE Terms; DROP TABLE Categories;";

    // Enough files that the two user tags each has take more than one page.
    private const int Files = 6_000;

    // Lists what the user sees: the file, the category, the term and what the term is.
    private const string UserTagsOfCloudSync = """
        SELECT i.Id || ' ' || c.Name || ':' || t.Text AS Value FROM FileLinks l JOIN Items i ON i.Id = l.ItemId JOIN Terms t ON t.Id = l.TermId JOIN Categories c ON c.Id = t.CategoryId WHERE l.Origin = 'User' ORDER BY 1
        """;

    private const string UserTagsOfPhotos = """
        SELECT p.ItemId || ' ' || c.Name || ':' || t.Text AS Value FROM FileTags f JOIN Photos p ON p.FileKey = f.FileKey JOIN Terms t ON t.TermKey = f.TermKey JOIN Categories c ON c.Id = t.CategoryId WHERE f.Origin = 'User' ORDER BY 1
        """;

    private const string TermsOfBoth = "SELECT t.Id || ' ' || c.Name || ':' || t.Text || ' ' || t.Source || ' ' || t.Status AS Value FROM Terms t JOIN Categories c ON c.Id = t.CategoryId ORDER BY 1";

    private readonly TemporaryPhotoDatabase photos = new();
    private readonly string folder = Directory.CreateTempSubdirectory("copy-from-cloudsync-").FullName;
    private readonly List<UserFileTagView?> asked = [];
    private ServiceProvider cloudSync = null!;
    private IIpcServer server = null!;
    private bool refuseSecondPage;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Socket => Path.Combine(folder, "daemon.sock");

    public async ValueTask InitializeAsync()
    {
        cloudSync = new ServiceCollection().AddLogging()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Path"] = Path.Combine(folder, "synthetic.db"),
                ["Telemetry:Database:Path"] = Path.Combine(folder, "telemetry.db")
            }).Build())
            .AddCloudSyncPersistence()
            .BuildServiceProvider();
        // Never the user's own files, which are the defaults.
        cloudSync.GetRequiredService<IOptions<DatabaseOptions>>().Value.Path.ShouldStartWith(folder);
        cloudSync.GetRequiredService<IOptions<TelemetryDatabaseOptions>>().Value.Path.ShouldStartWith(folder);
        await using (var context = await CloudSyncAsync()) await context.GetService<IMigrator>().MigrateAsync(LastMigrationWithClassification, Token);
        await ExecuteAsync(Seed);

        var kept = new KeptClassificationQuery(cloudSync.GetRequiredService<IKeptClassificationStore>(), cloudSync.GetRequiredService<IDatabaseState>());
        server = UnixSocketIpc.CreateServer(Socket);
        server.MapQuery<GetDaemonStatus, DaemonStatusView>((_, _) => Task.FromResult<Result<DaemonStatusView, IpcError>>(new DaemonStatusView(DaemonState.Running, "test", DateTimeOffset.UnixEpoch)));
        server.MapQuery<GetClassificationTerms, ClassificationTermsView>(kept.HandleAsync);
        server.MapQuery<ListUserFileTags, UserFileTagsView>((query, token) =>
        {
            asked.Add(query.After);

            return refuseSecondPage && query.After is not null
                ? Task.FromResult<Result<UserFileTagsView, IpcError>>(new Fail<UserFileTagsView, IpcError>(new HandlerFailed("interrupted")))
                : kept.HandleAsync(query, token);
        });
        _ = (await server.StartAsync(Token)).ShouldBeOfType<Ok<Unit, IpcError>>();
    }

    public async ValueTask DisposeAsync()
    {
        await server.DisposeAsync();
        await cloudSync.DisposeAsync();
        photos.Dispose();
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task bring_over_every_term_and_every_user_tag_and_keep_them_when_the_user_deletes_the_old_tables()
    {
        await UpgradeAsync();
        await IndexFilesAsync();
        var copy = Copy();

        (await copy.RunAsync(Token)).ShouldBeTrue(copy.Status.ToString());

        (copy.Status.State, copy.Status.TermsStored, copy.Status.TagsSent, copy.Status.TagsStored).ShouldBe((CopyState.Complete, 4, Files * 2L, Files * 2L));
        await ShouldMatchAsync();

        var (terms, tags) = (await PhotosAsync(TermsOfBoth), await PhotosAsync(UserTagsOfPhotos));
        await ExecuteAsync(DropByHand);
        await UpgradeAsync();

        (await Copy().RunAsync(Token)).ShouldBeTrue();

        (await PhotosAsync(TermsOfBoth)).ShouldBe(terms);
        (await PhotosAsync(UserTagsOfPhotos)).ShouldBe(tags);
    }

    [Fact]
    public async Task go_on_after_an_interruption_with_the_page_it_had_reached()
    {
        await UpgradeAsync();
        await IndexFilesAsync();
        refuseSecondPage = true;
        var interrupted = Copy();

        (await interrupted.RunAsync(Token)).ShouldBeFalse();

        interrupted.Status.State.ShouldBe(CopyState.Failed);
        (await PhotosAsync(UserTagsOfPhotos)).Count.ShouldBe(KeptClassificationQuery.MaxTags);

        refuseSecondPage = false;
        asked.Clear();
        var restarted = Copy();
        (await restarted.RunAsync(Token)).ShouldBeTrue(restarted.Status.ToString());

        asked[0].ShouldNotBeNull();
        restarted.Status.State.ShouldBe(CopyState.Complete);
        await ShouldMatchAsync();
    }

    [Fact]
    public async Task bring_over_the_terms_of_a_database_without_user_tags()
    {
        await ExecuteAsync("DELETE FROM FileLinks WHERE Origin = 'User'");
        await UpgradeAsync();
        await IndexFilesAsync();
        var copy = Copy();

        (await copy.RunAsync(Token)).ShouldBeTrue(copy.Status.ToString());

        (copy.Status.State, copy.Status.TermsStored, copy.Status.TagsStored).ShouldBe((CopyState.Complete, 4, 0L));
        await ShouldMatchAsync();
    }

    [Theory]
    [InlineData("20261227181225_DropClassification")] // the old form of the migration dropped the tables, before the later ones ran
    [InlineData(null)] // the user deleted them, after every migration
    public async Task need_no_copy_from_a_database_without_the_tables(string? migration)
    {
        await using (var context = await CloudSyncAsync()) await context.GetService<IMigrator>().MigrateAsync(migration, Token);
        await ExecuteAsync(DropByHand);
        await UpgradeAsync();
        await IndexFilesAsync();
        var copy = Copy();

        (await copy.RunAsync(Token)).ShouldBeTrue(copy.Status.ToString());

        copy.Status.State.ShouldBe(CopyState.NotNeeded);
        (await PhotosAsync(TermsOfBoth)).ShouldBeEmpty();
    }

    // Two user tags and one automatic tag on every file; the fourth term is ignored and on none.
    private static readonly string Seed = $"""
        INSERT INTO Accounts (Id, ProviderType, DisplayName, AccountIdentifier, CreatedUtc) VALUES ('A0000000-0000-0000-0000-000000000001', 'Fake', 'Ada', 'ada', 0);
        INSERT INTO SyncJobs (Id, AccountId, Name, LocalRootPath, RemoteRootId, Enabled, CreatedUtc, UpdatedUtc)
            VALUES ('B0000000-0000-0000-0000-000000000001', 'A0000000-0000-0000-0000-000000000001', 'Synthetic', '/synthetic', 'root', 1, 0, 0);
        WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < {Files})
            INSERT INTO Items (Id, SyncJobId, ItemType, RemoteItemId, LocalPath, CreatedUtc, UpdatedUtc, IsOnDisk)
            SELECT printf('%08X-0000-4000-8000-00000000000D', i), 'B0000000-0000-0000-0000-000000000001', 'File', 'r' || i, i || '.jpg', 0, 0, 1 FROM n;
        INSERT INTO ItemSnapshots (Id, ItemId, Size, ModifiedUtc, ObservedUtc, SnapshotSource) SELECT 'E' || substr(Id, 2), Id, 10, 0, 0, 'Local' FROM Items;
        INSERT INTO Categories (Id, Name) VALUES ('C0000000-0000-0000-0000-000000000001', 'Place'), ('C0000000-0000-0000-0000-000000000002', 'My own');
        INSERT INTO Terms (Id, Text, CategoryId, Source, Status) VALUES
            ('70000000-0000-0000-0000-000000000001', 'beach', 'C0000000-0000-0000-0000-000000000001', 'Seed', 'Active'),
            ('70000000-0000-0000-0000-000000000002', 'fête d''été', 'C0000000-0000-0000-0000-000000000002', 'User', 'Active'),
            ('70000000-0000-0000-0000-000000000003', 'jpg', 'C0000000-0000-0000-0000-000000000001', 'Auto', 'Active'),
            ('70000000-0000-0000-0000-000000000004', 'sand', 'C0000000-0000-0000-0000-000000000001', 'Suggested', 'Ignored');
        INSERT INTO FileLinks (ItemId, TermId, Origin) SELECT Items.Id, Terms.Id, CASE Text WHEN 'jpg' THEN 'Auto' ELSE 'User' END FROM Items, Terms WHERE Status = 'Active';
        """;

    private ClassificationCopy Copy() => new(() => UnixSocketIpc.CreateClient(Socket), photos.Database, NullLogger<ClassificationCopy>.Instance);

    private async Task ShouldMatchAsync()
    {
        (await PhotosAsync(TermsOfBoth)).ShouldBe(await CloudSyncAsync(TermsOfBoth));
        // Compared as sets of rows: a list assertion would print thousands of them.
        var (held, stored) = (await CloudSyncAsync(UserTagsOfCloudSync), await PhotosAsync(UserTagsOfPhotos));
        stored.Count.ShouldBe(held.Count);
        held.Except(stored).Concat(stored.Except(held)).Take(5).ShouldBeEmpty();
    }

    private async Task UpgradeAsync() => (await cloudSync.GetRequiredService<IDatabaseInitialiser>().InitialiseAsync(Token)).ShouldBeOfType<Ok<Unit, DatabaseError>>();

    // The files as the index sync stores them, under CloudSync's item ids.
    private async Task IndexFilesAsync()
    {
        await using var context = (await photos.MigratedAsync()).CreateContext();
        context.Photos.AddRange((await CloudSyncAsync("SELECT Id AS Value FROM Items")).Select(id => new Photo { ItemId = Guid.Parse(id), AccountName = "Ada", RelativePath = id, LocalPath = "/synthetic/" + id }));
        _ = context.SyncState.Add(new PhotoIndexSyncState { ChangeCursor = 1 });
        _ = await context.SaveChangesAsync(Token);
    }

    private Task<CloudSyncDbContext> CloudSyncAsync() => cloudSync.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);

    private async Task<List<string>> CloudSyncAsync(string sql)
    {
        await using var context = await CloudSyncAsync();

        return await context.Database.SqlQueryRaw<string>(sql).ToListAsync(Token);
    }

    private async Task<List<string>> PhotosAsync(string sql)
    {
        await using var context = photos.Database.CreateContext();

        return await context.Database.SqlQueryRaw<string>(sql).ToListAsync(Token);
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var context = await CloudSyncAsync();
        _ = await context.Database.ExecuteSqlRawAsync(sql, Token);
    }
}
