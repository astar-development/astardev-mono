using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AStarDev.CloudSync.Daemon.TestsUnit.IPC;

public sealed class IpcCrawlProgressSinkShould
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<(DaemonTestHost Host, SyncJob Job, RecordingIpcServer Server)> HostWithScopeAsync(RelativePath path)
    {
        var server = new RecordingIpcServer();
        var host = DaemonTestHost.Create(configureServices: services => services.RemoveAll<ICloudProvider>().AddSingleton<ICloudProvider>(new StubCloudProvider()).RemoveAll<IIpcServer>().AddSingleton<IIpcServer>(server));
        var account = await host.AddAccountAsync("id", AccountStatus.Connected, Token);
        var job = await host.AddJobAsync(account, "/tmp/cloudsync-crawl-sink", Token);
        await host.Services.GetRequiredService<ISyncScopeStore>().AddAsync(new SyncScope(job.Id, new RemoteItemId("photos-1"), path), Token);

        return (host, job, server);
    }

    [Fact]
    public async Task name_the_account_and_folder_when_a_folder_is_finished()
    {
        var (host, job, server) = await HostWithScopeAsync(new RelativePath("Pictures/Photos"));
        await using var _ = host;

        await host.Services.GetRequiredService<ICrawlProgressSink>().ReportAsync(new CrawlProgress(job.Id, new RemoteItemId("photos-1"), 40, true, 40), Token);

        var finished = server.Published.OfType<CrawlProgressChanged>().Single();
        finished.AccountId.ShouldBe(job.AccountId.Value);
        finished.FolderPath.ShouldBe("Pictures/Photos");
    }

    [Fact]
    public async Task leave_the_account_and_folder_out_while_a_folder_is_still_being_listed()
    {
        var (host, job, server) = await HostWithScopeAsync(new RelativePath("Pictures/Photos"));
        await using var _ = host;

        await host.Services.GetRequiredService<ICrawlProgressSink>().ReportAsync(new CrawlProgress(job.Id, new RemoteItemId("photos-1"), 20, false, 40), Token);

        var progress = server.Published.OfType<CrawlProgressChanged>().Single();
        progress.AccountId.ShouldBeNull();
        progress.FolderPath.ShouldBeNull();
    }

    [Fact]
    public async Task report_an_empty_folder_path_for_a_scope_that_covers_the_whole_drive()
    {
        var (host, job, server) = await HostWithScopeAsync(default);
        await using var _ = host;

        await host.Services.GetRequiredService<ICrawlProgressSink>().ReportAsync(new CrawlProgress(job.Id, new RemoteItemId("photos-1"), 40, true, 40), Token);

        server.Published.OfType<CrawlProgressChanged>().Single().FolderPath.ShouldBe(string.Empty);
    }

    [Fact]
    public async Task honour_cancellation()
    {
        var (host, job, _) = await HostWithScopeAsync(new RelativePath("Pictures"));
        await using var _ = host;

        await Should.ThrowAsync<OperationCanceledException>(() => host.Services.GetRequiredService<ICrawlProgressSink>().ReportAsync(new CrawlProgress(job.Id, new RemoteItemId("photos-1"), 40, true, 40), new CancellationToken(true)));
    }
}
