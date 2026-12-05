using AStarDev.CloudSync.Classification;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AStarDev.CloudSync.Daemon.TestsUnit.Classification;

public sealed class TagFilesByPathHandlerShould : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("cloudsync-tagging-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public async Task NotLinkAnIgnoredTerm()
    {
        await using var host = DaemonTestHost.Create();
        var item = await SeedFileAsync(host, "beach.jpg");
        var category = await AddCategoryAsync(host, "Scenery");
        var ignored = new Term(new TermId(Guid.NewGuid()), "beach", category.Id, TermSource.Suggested, TermStatus.Ignored);
        await host.Services.GetRequiredService<ITermStore>().AddAsync(ignored, Token);

        var tagging = await TagAsync(host, new PathTags(FullPath("beach.jpg"), [new PathTag("Beach", "scenery")]));

        tagging.Files.ShouldHaveSingleItem().Outcome.ShouldBe(PathTaggingOutcome.Tagged);
        (await TermsAsync(host)).ShouldHaveSingleItem().ShouldBe(ignored);
        (await LinksAsync(host, item)).ShouldBeEmpty();
    }

    [Fact]
    public async Task LeaveAnExistingTermUnchanged()
    {
        await using var host = DaemonTestHost.Create();
        var item = await SeedFileAsync(host, "jane.jpg");
        var category = await AddCategoryAsync(host, "People");
        var edited = new Term(new TermId(Guid.NewGuid()), "jane doe", category.Id, TermSource.User, TermStatus.Active);
        await host.Services.GetRequiredService<ITermStore>().AddAsync(edited, Token);

        var tagging = await TagAsync(host, new PathTags(FullPath("jane.jpg"), [new PathTag("  Jane   DOE ", "PEOPLE")]));

        tagging.Files.ShouldHaveSingleItem().Outcome.ShouldBe(PathTaggingOutcome.Tagged);
        (await TermsAsync(host)).ShouldHaveSingleItem().ShouldBe(edited);
        (await LinksAsync(host, item)).ShouldBe([edited.Id]);
    }

    [Fact]
    public async Task CreateNewTermsAsExternal()
    {
        await using var host = DaemonTestHost.Create();
        var item = await SeedFileAsync(host, "sunset.jpg");

        await TagAsync(host, new PathTags(FullPath("sunset.jpg"), [new PathTag("Sunset", "Hot Wallpapers"), new PathTag("sunset", "hot wallpapers")]));

        var category = (await host.Services.GetRequiredService<ICategoryStore>().ListAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<Category>, ClassificationError>>().Value.ShouldHaveSingleItem();
        category.Name.ShouldBe("Hot Wallpapers");
        var term = (await TermsAsync(host)).ShouldHaveSingleItem();
        (term.Text, term.CategoryId, term.Source, term.Status).ShouldBe(("sunset", category.Id, TermSource.External, TermStatus.Active));
        (await LinksAsync(host, item)).ShouldBe([term.Id]);
    }

    [Fact]
    public async Task ReportUnknownAndOutOfScopePaths()
    {
        await using var host = DaemonTestHost.Create();
        await SeedFileAsync(host, "known.jpg");
        var outside = Path.Combine(Path.GetTempPath(), $"elsewhere-{Guid.NewGuid():N}", "x.jpg");

        var tagging = await TagAsync(host,
            new PathTags(FullPath("known.jpg"), [new PathTag("cat", "Animals")]),
            new PathTags(FullPath("not-yet.jpg"), [new PathTag("cat", "Animals")]),
            new PathTags(outside, [new PathTag("cat", "Animals")]),
            new PathTags("relative/x.jpg", [new PathTag("cat", "Animals")]));

        tagging.Files.Select(file => (file.Path, file.Outcome)).ShouldBe([
            (FullPath("known.jpg"), PathTaggingOutcome.Tagged),
            (FullPath("not-yet.jpg"), PathTaggingOutcome.NotYetKnown),
            (outside, PathTaggingOutcome.OutsideScope),
            ("relative/x.jpg", PathTaggingOutcome.OutsideScope)]);
    }

    [Fact]
    public async Task KeepLinksAfterReclassify()
    {
        await using var host = DaemonTestHost.Create();
        var item = await SeedFileAsync(host, "photo.jpg");
        await TagAsync(host, new PathTags(FullPath("photo.jpg"), [new PathTag("Jane Doe", "People")]));
        var term = (await TermsAsync(host)).ShouldHaveSingleItem();

        await host.Services.GetRequiredService<IClassificationReclassifier>().StartAsync(new Progress<ReclassifyProgress>(), Token);

        (await LinksAsync(host, item)).ShouldContain(term.Id);
    }

    [Fact]
    public async Task RefuseInRecoveryMode()
    {
        await using var host = DaemonTestHost.Create(configureServices: services => services.RemoveAll<IDatabaseState>().AddSingleton<IDatabaseState>(new RecoveryState()));
        var handler = host.Services.GetRequiredService<TagFilesByPathHandler>();

        var result = await handler.HandleAsync(new TagFilesByPath(Guid.NewGuid(), [new PathTags(FullPath("a.jpg"), [new PathTag("cat", "Animals")])]), Token);

        result.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.Rejected);
    }

    private string FullPath(string name) => Path.Combine(root, name);

    private async Task<ItemId> SeedFileAsync(DaemonTestHost host, string name)
    {
        var account = await host.AddAccountAsync("ada", AccountStatus.Connected, Token);
        var job = await host.AddJobAsync(account, root, Token);
        await host.Services.GetRequiredService<ISyncScopeStore>().AddAsync(new SyncScope(job.Id, new RemoteItemId("root")), Token);
        var path = new RelativePath(name);
        await host.Services.GetRequiredService<ILocalObservationStore>().RecordAsync(job.Id, [new LocalSnapshot(path, 4, DateTimeOffset.UnixEpoch, null, null)], [], DateTimeOffset.UnixEpoch, Token);

        return (await host.Services.GetRequiredService<IItemStateStore>().ListAtPathsAsync(job.Id, [path], Token)).ShouldBeOfType<Ok<IReadOnlyList<StoredItem>, StoreError>>().Value.ShouldHaveSingleItem().ItemId;
    }

    private static async Task<Category> AddCategoryAsync(DaemonTestHost host, string name)
    {
        var category = new Category(new CategoryId(Guid.NewGuid()), name);
        await host.Services.GetRequiredService<ICategoryStore>().AddAsync(category, Token);

        return category;
    }

    private static async Task<FileTaggingView> TagAsync(DaemonTestHost host, params PathTags[] files)
    {
        var handler = host.Services.GetRequiredService<TagFilesByPathHandler>();
        var taggingId = Guid.NewGuid();

        (await handler.HandleAsync(new TagFilesByPath(taggingId, files), Token)).ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.ShouldBe(new CommandResult(CommandOutcome.Accepted));

        return (await handler.HandleAsync(new GetFileTagging(taggingId), Token)).ShouldBeOfType<Ok<FileTaggingView, IpcError>>().Value;
    }

    private static async Task<IReadOnlyList<Term>> TermsAsync(DaemonTestHost host)
        => (await host.Services.GetRequiredService<ITermStore>().ListAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<Term>, ClassificationError>>().Value;

    private static async Task<IReadOnlyList<TermId>> LinksAsync(DaemonTestHost host, ItemId item)
        => (await host.Services.GetRequiredService<IFileClassificationStore>().GetTermsForItemAsync(item, Token)).ShouldBeOfType<Ok<IReadOnlyList<TermId>, ClassificationError>>().Value;

    private sealed class RecoveryState : IDatabaseState
    {
        public DatabaseMode Mode => DatabaseMode.Recovery;

        public string? RecoveryReason => "corrupt";
    }
}
