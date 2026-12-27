using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Daemon.TestsIntegration.Images;

public sealed class ImageFilesQueriesShould
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task list_the_saved_images_and_nothing_once_nothing_changed_after_the_first_pages_cursor()
    {
        await using var host = await HostAsync();
        await SaveFilesAsync(host, "Pictures/beach.jpg", "Pictures/sea.HEIC", "Docs/c.txt");

        var full = await PageAsync(host, new ListImageFiles());
        var changes = await PageAsync(host, new ListImageFiles(SinceChange: full.ChangeCursor));

        full.Files.Select(file => file.RelativePath).ShouldBe(["Pictures/beach.jpg", "Pictures/sea.HEIC"], ignoreOrder: true);
        full.Files.ShouldAllBe(file => file.LocalPath == null && file.AccountName == "id@example.com");
        (full.NextAfterItemId, full.FullResyncRequired).ShouldBe((null, false));
        changes.Files.ShouldBeEmpty();
        changes.RemovedItemIds.ShouldBeEmpty();
    }

    [Fact]
    public async Task list_the_images_of_a_removed_account_as_removed_since_the_last_listing()
    {
        await using var host = await HostAsync();
        await SaveFilesAsync(host, "Pictures/beach.jpg");
        var full = await PageAsync(host, new ListImageFiles());
        var account = (await host.Services.GetRequiredService<IAccountStore>().ListAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<Account>, StoreError>>().Value.ShouldHaveSingleItem();

        (await host.Services.GetRequiredService<IAccountStore>().RemoveAsync(account.Id, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        var changes = await PageAsync(host, new ListImageFiles(SinceChange: full.ChangeCursor));

        changes.RemovedItemIds.ShouldBe([full.Files.ShouldHaveSingleItem().ItemId]);
    }

    [Fact]
    public async Task list_videos_too_only_when_asked()
    {
        await using var host = await HostAsync();
        await SaveFilesAsync(host, "Pictures/beach.jpg", "Videos/surf.MP4", "Docs/c.txt");

        (await PageAsync(host, new ListImageFiles())).Files.Select(file => file.RelativePath).ShouldBe(["Pictures/beach.jpg"]);
        (await PageAsync(host, new ListImageFiles(IncludeVideos: true))).Files.Select(file => file.RelativePath).ShouldBe(["Pictures/beach.jpg", "Videos/surf.MP4"], ignoreOrder: true);
    }

    internal static async Task<ImageFilePage> PageAsync(DaemonTestHost host, ListImageFiles query)
        => (await host.Services.GetRequiredService<ImageFilesQuery>().HandleAsync(query, Token)).ShouldBeOfType<Ok<ImageFilePage, IpcError>>().Value;

    private static async Task<DaemonTestHost> HostAsync()
    {
        var host = DaemonTestHost.Create();
        await host.InitialiseDatabaseAsync(Token);

        return host;
    }

    private static async Task SaveFilesAsync(DaemonTestHost host, params string[] paths)
    {
        var account = await host.AddAccountAsync("id", AccountStatus.Connected, Token);
        var job = await host.AddJobAsync(account, "/tmp/cloudsync-images", Token);
        var scope = new SyncScope(job.Id, new RemoteItemId("root"));
        await host.Services.GetRequiredService<ISyncScopeStore>().AddAsync(scope, Token);
        var items = paths.Select((path, index) => new ProviderItem(new RemoteItemId($"remote-{index}"), new RelativePath(path), ItemType.File, 10, DateTimeOffset.UnixEpoch));
        await host.Services.GetRequiredService<IItemIndexStore>().SavePageAsync(scope, [.. items], CrawlCheckpoint.None, DateTimeOffset.UnixEpoch, Token);
    }
}
