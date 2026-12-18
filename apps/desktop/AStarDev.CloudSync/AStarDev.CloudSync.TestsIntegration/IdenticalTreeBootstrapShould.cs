using System.Text;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.FakeProvider;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.TestsIntegration;

[Collection("Operation scheduler metrics")]
public sealed class IdenticalTreeBootstrapShould : IDisposable
{
    private static readonly RemoteItemId Root = new("root");

    private readonly string root = Directory.CreateTempSubdirectory("cloudsync-identical-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Theory]
    [InlineData(BootstrapMode.Merge)]
    [InlineData(BootstrapMode.Download)]
    [InlineData(BootstrapMode.Upload)]
    public async Task queue_no_transfers_and_no_conflicts_when_both_trees_hold_the_same_files(BootstrapMode mode)
    {
        var provider = new FakeCloudProvider(pageSize: 100);
        AddOnBothSides(provider, "r1", "a.txt", "abc");
        AddOnBothSides(provider, "r2", "b.txt", "The quick brown fox jumps over the lazy dog");
        await using var host = CreateHost(provider);
        var job = await SeedAsync(host, mode);

        (await host.Services.GetRequiredService<InitialCrawler>().CrawlAsync(job.Id, Token)).ShouldBeOfType<Ok<CrawlSummary, StoreError>>();
        (await host.Services.GetRequiredService<LocalObserver>().ScanAsync(job, default, Token)).ShouldBeOfType<Ok<Unit, LocalObservationError>>();
        var summary = (await host.Services.GetRequiredService<SyncPlanner>().PlanAsync(job.Id, Token)).ShouldBeOfType<Ok<PlanSummary, StoreError>>().Value;

        summary.ShouldBe(new PlanSummary(0, 0));
        (await host.Services.GetRequiredService<IOperationStore>().ListAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<Operation>, StoreError>>().Value.ShouldBeEmpty();
        (await host.Services.GetRequiredService<IConflictStore>().ListOpenAsync(job.Id, Token)).ShouldBeOfType<Ok<IReadOnlyList<Conflict>, StoreError>>().Value.ShouldBeEmpty();
    }

    private void AddOnBothSides(FakeCloudProvider provider, string id, string path, string content)
    {
        var bytes = Encoding.ASCII.GetBytes(content);
        provider.AddItem(new ProviderItem(new RemoteItemId(id), new RelativePath(path), ItemType.File, bytes.Length, DateTimeOffset.UnixEpoch));
        provider.Contents[new RemoteItemId(id)] = bytes;
        File.WriteAllBytes(Path.Combine(root, path), bytes);
    }

    private static DatabaseTestHost CreateHost(FakeCloudProvider provider)
        => DatabaseTestHost.Create(services =>
        {
            services.AddSingleton<ICloudProvider>(provider);
            services.AddSingleton<ICrawlProgressSink>(new RecordingProgressSink());
            services.AddSingleton(TimeProvider.System);
            services.AddSyncEngine();
        });

    private async Task<SyncJob> SeedAsync(DatabaseTestHost host, BootstrapMode mode)
    {
        await host.Services.GetRequiredService<IDatabaseInitialiser>().InitialiseAsync(Token);
        var account = new Account(new AccountId(Guid.NewGuid()), "OneDrive", "ada@example.com", "acct-1", DateTimeOffset.UnixEpoch);
        var job = new SyncJob(new SyncJobId(Guid.NewGuid()), account.Id, "OneDrive", root, Root, mode, true, account.CreatedUtc, account.CreatedUtc);
        (await host.Services.GetRequiredService<IAccountStore>().AddAsync(account, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        (await host.Services.GetRequiredService<ISyncJobStore>().AddAsync(job, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        (await host.Services.GetRequiredService<ISyncScopeStore>().AddAsync(new SyncScope(job.Id, Root), Token)).ShouldBeOfType<Ok<Unit, StoreError>>();

        return job;
    }
}
