using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Persistence.TestsUnit;

public sealed class KeptClassificationStoreShould
{
    private const string Place = "C0000000-0000-0000-0000-000000000001";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task page_every_term_with_its_category_source_and_whether_it_is_ignored()
    {
        await using var host = await SeededAsync();
        var store = Store(host);

        var first = Held(await store.ListTermsAsync(0, 2, Token));
        var second = Held(await store.ListTermsAsync(2, 2, Token));

        first.Categories.ShouldBe([new KeptCategory(Guid.Parse(Place), "Place")]);
        second.Categories.ShouldBe(first.Categories);
        (first.Total, second.Total).ShouldBe((3, 3));
        first.Terms.Concat(second.Terms).Select(term => (term.Text, term.CategoryId, term.Source, term.Ignored))
            .ShouldBe([("beach", Guid.Parse(Place), "User", false), ("jpg", Guid.Parse(Place), "Seed", false), ("sand", Guid.Parse(Place), "Suggested", true)]);
    }

    [Fact]
    public async Task page_the_user_tags_only_of_files_that_are_stored_somewhere()
    {
        await using var host = await SeededAsync();
        var store = Store(host);

        var first = Held(await store.ListUserTagsAsync(Option.None<KeptTag>(), 2, Token));
        var second = Held(await store.ListUserTagsAsync(Option.Some(first.Tags[^1]), 2, Token));

        // Two files with "beach" and "sand" each; the third is stored nowhere.
        (first.HasMore, first.Total, second.HasMore, second.Total).ShouldBe((true, Option.Some(4L), false, Option.None<long>()));
        first.Tags.Concat(second.Tags).Select(tag => $"{tag.ItemId.Value.ToString()[^1]}{tag.TermId.ToString()[^1]}").ShouldBe(["11", "13", "21", "23"]);
    }

    [Theory]
    [InlineData("DELETE FROM FileLinks; DELETE FROM Terms; DELETE FROM Categories")]
    [InlineData("DROP TABLE FileLinks; DROP TABLE Terms; DROP TABLE Categories")]
    public async Task hold_nothing_without_a_category_or_without_the_tables(string sql)
    {
        await using var host = await SeededAsync();
        await ExecuteAsync(host, sql);

        (await Store(host).ListTermsAsync(0, 1, Token)).ShouldBeOfType<Ok<Option<KeptTermsPage>, StoreError>>().Value.ShouldBeOfType<Option<KeptTermsPage>.None>();
        (await Store(host).ListUserTagsAsync(Option.None<KeptTag>(), 1, Token)).ShouldBeOfType<Ok<Option<KeptTagsPage>, StoreError>>().Value.ShouldBeOfType<Option<KeptTagsPage>.None>();
    }

    [Fact]
    public async Task fail_rather_than_hold_nothing_when_only_some_tables_are_gone()
    {
        await using var host = await SeededAsync();
        await ExecuteAsync(host, "PRAGMA foreign_keys = OFF; DROP TABLE Categories; PRAGMA foreign_keys = ON");

        (await Store(host).ListTermsAsync(0, 1, Token)).ShouldBeOfType<Fail<Option<KeptTermsPage>, StoreError>>().Error.Value.ShouldBeOfType<StorageFailed>();
    }

    private static T Held<T>(Result<Option<T>, StoreError> result) => result.ShouldBeOfType<Ok<Option<T>, StoreError>>().Value.ShouldBeOfType<Option<T>.Some>().Value;

    private static IKeptClassificationStore Store(PersistenceTestHost host) => host.Services.GetRequiredService<IKeptClassificationStore>();

    private static async Task<PersistenceTestHost> SeededAsync()
    {
        var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        await ExecuteAsync(host, $"""
            INSERT INTO Items (Id, SyncJobId, ItemType, RemoteItemId, LocalPath, CreatedUtc, UpdatedUtc, IsOnDisk)
                SELECT 'D0000000-0000-0000-0000-00000000000' || n, Id, 'File', 'r' || n, n || '.jpg', 0, 0, 1 FROM SyncJobs, (SELECT 1 AS n UNION ALL SELECT 2 UNION ALL SELECT 3);
            INSERT INTO ItemSnapshots (Id, ItemId, Size, ModifiedUtc, ObservedUtc, SnapshotSource) SELECT 'E' || substr(Id, 2), Id, 10, 0, 0, 'Local' FROM Items WHERE LocalPath <> '3.jpg';
            INSERT INTO Categories (Id, Name) VALUES ('{Place}', 'Place');
            INSERT INTO Terms (Id, Text, CategoryId, Source, Status) VALUES ('70000000-0000-0000-0000-000000000001', 'beach', '{Place}', 'User', 'Active'),
                ('70000000-0000-0000-0000-000000000002', 'jpg', '{Place}', 'Seed', 'Active'), ('70000000-0000-0000-0000-000000000003', 'sand', '{Place}', 'Suggested', 'Ignored');
            INSERT INTO FileLinks (ItemId, TermId, Origin) SELECT Items.Id, Terms.Id, CASE Text WHEN 'jpg' THEN 'Auto' ELSE 'User' END FROM Items, Terms;
            """);

        return host;
    }

    private static async Task ExecuteAsync(PersistenceTestHost host, string sql)
    {
        await using var context = await host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);
        await context.Database.ExecuteSqlRawAsync(sql, Token);
    }
}
