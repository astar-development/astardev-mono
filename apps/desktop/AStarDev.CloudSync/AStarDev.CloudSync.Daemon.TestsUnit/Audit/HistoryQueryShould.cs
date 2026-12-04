using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AStarDev.CloudSync.Daemon.TestsUnit.Audit;

public sealed class HistoryQueryShould
{
    private static readonly DateTimeOffset Stamp = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly string[] sourceArray = ["Reports/a.txt", "Photos/b.jpg", "Docs/c.md"];

    private static async Task<(DaemonTestHost Host, SyncJob Job, IReadOnlyDictionary<string, ItemId> Items)> SeedAsync(Action<IServiceCollection>? configure = null)
    {
        var host = DaemonTestHost.Create(configureServices: services =>
        {
            services.RemoveAll<ICloudProvider>().AddSingleton<ICloudProvider>(new StubCloudProvider());
            configure?.Invoke(services);
        });
        var account = await host.AddAccountAsync("id", AccountStatus.Connected, Token);
        var job = await host.AddJobAsync(account, "/tmp/cloudsync-history", Token);
        var local = sourceArray.Select(path => new LocalSnapshot(new RelativePath(path), 42, Stamp, null, null)).ToList();
        await host.Services.GetRequiredService<ILocalObservationStore>().RecordAsync(job.Id, local, [], Stamp, Token);
        var stored = (await host.Services.GetRequiredService<IItemStateStore>().ListAsync(job.Id, Token)).ShouldBeOfType<Ok<IReadOnlyList<StoredItem>, StoreError>>().Value;

        return (host, job, stored.ToDictionary(item => item.Path.Value, item => item.ItemId));
    }

    private static async Task<Operation> AddAsync(DaemonTestHost host, SyncJob job, ItemId item, OperationType type, OperationStatus status, DateTimeOffset createdUtc, DateTimeOffset? finishedUtc = null)
    {
        var operation = new Operation(new OperationId(Guid.NewGuid()), job.Id, item, type, OperationPriority.Background, status, 0, DateTimeOffset.UnixEpoch, null, createdUtc, FinishedUtc: finishedUtc);
        await host.Services.GetRequiredService<IOperationStore>().EnqueueAsync(operation, Token);

        return operation;
    }

    private static async Task<IReadOnlyList<HistoryEntryView>> QueryAsync(DaemonTestHost host, GetHistory query)
    {
        var result = await host.Services.GetRequiredService<HistoryQuery>().HandleAsync(query, Token);

        return result.ShouldBeOfType<Ok<HistoryView, IpcError>>().Value.Entries;
    }

    [Fact]
    public async Task list_completed_and_failed_operations_newest_first()
    {
        var (host, job, items) = await SeedAsync();
        await using var _ = host;
        var oldest = await AddAsync(host, job, items["Reports/a.txt"], OperationType.UploadFile, OperationStatus.Completed, Stamp.AddDays(-2));
        var newest = await AddAsync(host, job, items["Photos/b.jpg"], OperationType.DownloadFile, OperationStatus.DeadLetter, Stamp);
        var middle = await AddAsync(host, job, items["Docs/c.md"], OperationType.DeleteLocal, OperationStatus.Completed, Stamp.AddDays(-1));
        await AddAsync(host, job, items["Reports/a.txt"], OperationType.RenameLocal, OperationStatus.Pending, Stamp.AddDays(1));

        var entries = await QueryAsync(host, new GetHistory());

        entries.Select(entry => entry.OperationId).ShouldBe([newest.Id.Value, middle.Id.Value, oldest.Id.Value]);
        entries.Select(entry => entry.Status).ShouldBe(["Failed", "Completed", "Completed"]);
        entries[0].ShouldBe(new HistoryEntryView(newest.Id.Value, "OneDrive", "DownloadFile", "Failed", Stamp, "Photos/b.jpg", 42));
    }

    [Fact]
    public async Task list_an_operation_queued_first_but_finished_last_at_the_top_of_the_screen_and_the_export()
    {
        var (host, job, items) = await SeedAsync();
        await using var _ = host;
        var queuedFirst = await AddAsync(host, job, items["Reports/a.txt"], OperationType.UploadFile, OperationStatus.Pending, Stamp.AddDays(-2));
        var queuedLast = await AddAsync(host, job, items["Photos/b.jpg"], OperationType.UploadFile, OperationStatus.Pending, Stamp.AddDays(-1));
        var store = host.Services.GetRequiredService<IOperationStore>();
        await store.ClaimNextAsync(DateTimeOffset.UtcNow, 100, Token);
        await store.CompleteAsync(queuedLast.Id, Token);
        await store.FailAsync(queuedFirst.Id, "forbidden", null, Token);

        var entries = await QueryAsync(host, new GetHistory());
        var exported = await host.Services.GetRequiredService<ExportQuery>().HandleAsync(new ExportHistory(new GetHistory()), Token);

        entries.Select(entry => entry.OperationId).ShouldBe([queuedFirst.Id.Value, queuedLast.Id.Value]);
        var rows = exported.ShouldBeOfType<Ok<ExportView, IpcError>>().Value.Csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Skip(1);
        rows.Select(row => row.Split(',')[0]).ShouldBe(entries.Select(entry => entry.OperationId.ToString()));
    }

    [Fact]
    public async Task time_and_date_filter_an_operation_by_when_it_finished()
    {
        var (host, job, items) = await SeedAsync();
        await using var _ = host;
        var finishedLate = await AddAsync(host, job, items["Reports/a.txt"], OperationType.UploadFile, OperationStatus.Completed, Stamp.AddDays(-10), Stamp);
        var neverTimed = await AddAsync(host, job, items["Photos/b.jpg"], OperationType.UploadFile, OperationStatus.Completed, Stamp.AddDays(-5));

        var recent = await QueryAsync(host, new GetHistory(From: Stamp.AddDays(-1)));
        var earlier = await QueryAsync(host, new GetHistory(To: Stamp.AddDays(-1)));

        recent.ShouldHaveSingleItem().ShouldSatisfyAllConditions(entry => entry.OperationId.ShouldBe(finishedLate.Id.Value), entry => entry.Timestamp.ShouldBe(Stamp));
        earlier.ShouldHaveSingleItem().ShouldSatisfyAllConditions(entry => entry.OperationId.ShouldBe(neverTimed.Id.Value), entry => entry.Timestamp.ShouldBe(Stamp.AddDays(-5)));
    }

    [Fact]
    public async Task list_only_the_newest_operations_so_the_answer_fits_an_ipc_frame()
    {
        var (host, job, items) = await SeedAsync();
        await using var _ = host;
        var total = ApplicationConstants.HistoryListLimit + 5;
        for (var index = 0; index < total; index++) await AddAsync(host, job, items["Docs/c.md"], OperationType.DownloadFile, OperationStatus.Completed, Stamp.AddSeconds(index));

        var entries = await QueryAsync(host, new GetHistory());

        entries.Count.ShouldBe(ApplicationConstants.HistoryListLimit);
        entries[0].Timestamp.ShouldBe(Stamp.AddSeconds(total - 1));
    }

    [Fact]
    public async Task export_every_operation_without_the_screen_limit()
    {
        var (host, job, items) = await SeedAsync();
        await using var _ = host;
        var total = ApplicationConstants.HistoryListLimit + 5;
        for (var index = 0; index < total; index++) await AddAsync(host, job, items["Docs/c.md"], OperationType.DownloadFile, OperationStatus.Completed, Stamp.AddSeconds(index));

        var result = await host.Services.GetRequiredService<ExportQuery>().HandleAsync(new ExportHistory(new GetHistory()), Token);

        result.ShouldBeOfType<Ok<ExportView, IpcError>>().Value.Csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length.ShouldBe(total + 1);
    }

    [Fact]
    public async Task filter_by_status_and_date_range()
    {
        var (host, job, items) = await SeedAsync();
        await using var _ = host;
        await AddAsync(host, job, items["Reports/a.txt"], OperationType.UploadFile, OperationStatus.Completed, Stamp.AddDays(-10));
        var inRange = await AddAsync(host, job, items["Photos/b.jpg"], OperationType.UploadFile, OperationStatus.DeadLetter, Stamp.AddDays(-3));
        await AddAsync(host, job, items["Docs/c.md"], OperationType.UploadFile, OperationStatus.Completed, Stamp.AddDays(-3));
        await AddAsync(host, job, items["Docs/c.md"], OperationType.DeleteRemote, OperationStatus.DeadLetter, Stamp);

        var failed = await QueryAsync(host, new GetHistory(Status: "failed"));
        var narrowed = await QueryAsync(host, new GetHistory(Status: "Failed", From: Stamp.AddDays(-5), To: Stamp.AddDays(-1)));
        var byType = await QueryAsync(host, new GetHistory(Type: "DeleteRemote"));
        var byProvider = await QueryAsync(host, new GetHistory(Provider: "Dropbox"));

        failed.Count.ShouldBe(2);
        narrowed.Select(entry => entry.OperationId).ShouldBe([inRange.Id.Value]);
        byType.ShouldHaveSingleItem().Type.ShouldBe("DeleteRemote");
        byProvider.ShouldBeEmpty();
    }

    [Fact]
    public async Task filter_by_path()
    {
        var (host, job, items) = await SeedAsync();
        await using var _ = host;
        await AddAsync(host, job, items["Reports/a.txt"], OperationType.UploadFile, OperationStatus.Completed, Stamp);
        await AddAsync(host, job, items["Photos/b.jpg"], OperationType.UploadFile, OperationStatus.Completed, Stamp.AddMinutes(-1));

        var matching = await QueryAsync(host, new GetHistory(Path: "photos"));
        var blank = await QueryAsync(host, new GetHistory(Path: " "));

        matching.ShouldHaveSingleItem().Path.ShouldBe("Photos/b.jpg");
        blank.Count.ShouldBe(2);
    }

    [Theory]
    [InlineData("ÄRGER", "Docs/ärger_100%.txt")]
    [InlineData("σ", "Docs/Σ.txt")]
    [InlineData("100%", "Docs/ärger_100%.txt")]
    [InlineData("_1", "Docs/ärger_100%.txt")]
    [InlineData("%", "Docs/ärger_100%.txt")]
    [InlineData("moved/from", "Moved/From.txt")]
    [InlineData("gone", "Gone/Baseline.txt")]
    public async Task match_the_path_the_entry_shows_ignoring_case_and_taking_every_character_literally(string text, string expected)
    {
        var (host, job, items) = await SeedAsync();
        await using var _ = host;
        var observations = host.Services.GetRequiredService<ILocalObservationStore>();
        string[] more = ["Docs/ärger_100%.txt", "Docs/Σ.txt", "Docs/x100.txt", "Renamed/To.txt"];
        await observations.RecordAsync(job.Id, [.. more.Select(path => new LocalSnapshot(new RelativePath(path), 42, Stamp, null, null))], [], Stamp, Token);
        var rows = (await host.Services.GetRequiredService<IItemStateStore>().ListAsync(job.Id, Token)).ShouldBeOfType<Ok<IReadOnlyList<StoredItem>, StoreError>>().Value.ToDictionary(item => item.Path.Value, item => item.ItemId);
        await observations.RecordAsync(job.Id, [], [new RelativePath("Renamed/To.txt")], Stamp.AddMinutes(1), Token);
        await BaselineAsync(host, job, rows["Renamed/To.txt"], "Moved/From.txt");
        var rowless = new ItemId(Guid.NewGuid());
        await BaselineAsync(host, job, rowless, "Gone/Baseline.txt");
        foreach (var item in items.Values.Concat(more.Select(path => rows[path])).Append(rowless).Append(new ItemId(Guid.NewGuid())))
            await AddAsync(host, job, item, OperationType.UploadFile, OperationStatus.Completed, Stamp);

        var matching = await QueryAsync(host, new GetHistory(Path: text));

        matching.ShouldHaveSingleItem().Path.ShouldBe(expected);
    }

    [Fact]
    public async Task find_matches_older_than_the_screen_limit_and_read_the_state_of_only_the_matches()
    {
        var reads = new RequestedItemIds();
        var (host, job, items) = await SeedAsync(services => services.AddSingleton<IItemStateStore>(provider => reads.Wrap(provider)));
        await using var _ = host;
        var match = await AddAsync(host, job, items["Photos/b.jpg"], OperationType.UploadFile, OperationStatus.Completed, Stamp.AddDays(-1));
        for (var index = 0; index < ApplicationConstants.HistoryListLimit + 5; index++) await AddAsync(host, job, items["Docs/c.md"], OperationType.DownloadFile, OperationStatus.Completed, Stamp.AddSeconds(index));
        reads.Requested.Clear();

        var entries = await QueryAsync(host, new GetHistory(Path: "photos"));

        entries.ShouldHaveSingleItem().OperationId.ShouldBe(match.Id.Value);
        reads.Requested.ShouldBe([items["Photos/b.jpg"]]);
    }

    private static async Task BaselineAsync(DaemonTestHost host, SyncJob job, ItemId item, string path)
    {
        var staged = host.Services.GetRequiredService<IKnownSnapshotStore>();
        var operation = new OperationId(Guid.NewGuid());
        await staged.StageAsync(job.Id, operation, item, new KnownSnapshot(new RelativePath(path), 42, Stamp, null, null), Token);
        (await staged.CommitAsync(operation, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
    }

    [Fact]
    public async Task return_an_empty_list_when_nothing_has_finished()
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        await host.InitialiseDatabaseAsync(Token);

        (await QueryAsync(host, new GetHistory())).ShouldBeEmpty();
    }

    [Fact]
    public async Task honour_cancellation()
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => host.Services.GetRequiredService<HistoryQuery>().HandleAsync(new GetHistory(), cancelled.Token));
    }
}
