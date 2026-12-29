using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Daemon.TestsUnit.Sync;

public sealed class SyncScopeHandlersShould : IDisposable
{
    private readonly string localRoot = Directory.CreateTempSubdirectory("cloudsync-scope-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(localRoot, recursive: true);

    [Fact]
    public async Task add_a_scope_to_the_job()
    {
        await using var host = DaemonTestHost.CreateWith(Provider());
        var job = await NewJobAsync(host);

        var result = await host.Services.GetRequiredService<AddSyncScopeHandler>().HandleAsync(new AddSyncScope(job.Id.Value, "docs"), Token);
        var listed = await host.Services.GetRequiredService<ISyncScopeStore>().ListAsync(job.Id, Token);

        result.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.Accepted);
        listed.ShouldBeOfType<Ok<IReadOnlyList<SyncScope>, StoreError>>().Value.ShouldBe([new SyncScope(job.Id, new RemoteItemId("docs"), new RelativePath("docs"))]);
    }

    [Fact]
    public async Task reject_a_scope_for_a_folder_the_drive_does_not_hold()
    {
        await using var host = DaemonTestHost.CreateWith(Provider());
        var job = await NewJobAsync(host);

        var result = await host.Services.GetRequiredService<AddSyncScopeHandler>().HandleAsync(new AddSyncScope(job.Id.Value, "missing"), Token);
        var listed = await host.Services.GetRequiredService<ISyncScopeStore>().ListAsync(job.Id, Token);

        result.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.Rejected);
        listed.ShouldBeOfType<Ok<IReadOnlyList<SyncScope>, StoreError>>().Value.ShouldBeEmpty();
    }

    [Fact]
    public async Task list_local_folders_no_scope_covers_as_not_synced()
    {
        await using var host = DaemonTestHost.CreateWith(Provider());
        var job = await NewJobAsync(host);
        foreach (var name in new[] { "docs", "stray", "Archive" }) Directory.CreateDirectory(Path.Combine(localRoot, name));
        await host.Services.GetRequiredService<AddSyncScopeHandler>().HandleAsync(new AddSyncScope(job.Id.Value, "docs"), Token);

        var view = await host.Services.GetRequiredService<SyncScopesQuery>().HandleAsync(new GetSyncScopes(job.Id.Value), Token);

        view.ShouldBeOfType<Ok<SyncScopesView, IpcError>>().Value.UnsyncedFolders.ShouldBe(["Archive", "stray"]);
    }

    [Fact]
    public async Task list_every_local_folder_as_not_synced_while_no_scope_exists()
    {
        await using var host = DaemonTestHost.CreateWith(Provider());
        var job = await NewJobAsync(host);
        Directory.CreateDirectory(Path.Combine(localRoot, "stray"));

        var view = await host.Services.GetRequiredService<SyncScopesQuery>().HandleAsync(new GetSyncScopes(job.Id.Value), Token);

        view.ShouldBeOfType<Ok<SyncScopesView, IpcError>>().Value.UnsyncedFolders.ShouldBe(["stray"]);
    }

    [Fact]
    public async Task list_no_unsynced_folders_for_an_unknown_job()
    {
        await using var host = DaemonTestHost.CreateWith(Provider());
        await host.InitialiseDatabaseAsync(Token);

        var view = await host.Services.GetRequiredService<SyncScopesQuery>().HandleAsync(new GetSyncScopes(Guid.NewGuid()), Token);

        view.ShouldBeOfType<Ok<SyncScopesView, IpcError>>().Value.UnsyncedFolders.ShouldBeEmpty();
    }

    [Fact]
    public async Task record_a_scope_change_in_the_journal()
    {
        await using var host = DaemonTestHost.CreateWith(Provider());
        var job = await NewJobAsync(host);

        await host.Services.GetRequiredService<AddSyncScopeHandler>().HandleAsync(new AddSyncScope(job.Id.Value, "docs"), Token);
        await host.Services.GetRequiredService<RemoveSyncScopeHandler>().HandleAsync(new RemoveSyncScope(job.Id.Value, "docs"), Token);
        var entries = await host.Services.GetRequiredService<IEventJournal>().ListAsync(job.Id.Value, Token);

        var listed = entries.ShouldBeOfType<Ok<IReadOnlyList<JournalEntry>, StoreError>>().Value;
        listed.Select(entry => entry.EventType).ShouldBe(["SyncScopeAdded", "SyncScopeRemoved"]);
        listed[0].PayloadJson.ShouldContain("docs");
    }

    [Fact]
    public async Task start_the_crawl_when_the_first_scope_is_added()
    {
        var provider = new StubCloudProvider { ChildrenResult = Folders(), SnapshotResult = new Ok<ProviderSnapshotPage, ProviderError>(new ProviderSnapshotPage([StubCloudProvider.Item("a")], null, new DeltaToken("delta-1"))) };
        await using var host = DaemonTestHost.CreateWith(provider);
        var job = await NewJobAsync(host);

        await host.Services.GetRequiredService<AddSyncScopeHandler>().HandleAsync(new AddSyncScope(job.Id.Value, "docs"), Token);

        (await CompletedAsync(host, new SyncScope(job.Id, new RemoteItemId("docs")))).Completed.ShouldBeTrue();
    }

    [Fact]
    public async Task crawl_a_scope_added_later_without_waiting_for_the_polling_interval()
    {
        var provider = new StubCloudProvider { ChildrenResult = Folders(), SnapshotResult = new Ok<ProviderSnapshotPage, ProviderError>(new ProviderSnapshotPage([StubCloudProvider.Item("a")], null, new DeltaToken("delta-1"))) };
        await using var host = DaemonTestHost.CreateWith(provider);
        var job = await NewJobAsync(host);
        var handler = host.Services.GetRequiredService<AddSyncScopeHandler>();
        await handler.HandleAsync(new AddSyncScope(job.Id.Value, "docs"), Token);
        (await CompletedAsync(host, new SyncScope(job.Id, new RemoteItemId("docs")))).Completed.ShouldBeTrue();

        await handler.HandleAsync(new AddSyncScope(job.Id.Value, "notes"), Token);

        (await CompletedAsync(host, new SyncScope(job.Id, new RemoteItemId("notes")))).Completed.ShouldBeTrue();
    }

    [Fact]
    public async Task reject_a_scope_for_an_unknown_job()
    {
        await using var host = DaemonTestHost.CreateWith(Provider());
        await host.InitialiseDatabaseAsync(Token);

        var result = await host.Services.GetRequiredService<AddSyncScopeHandler>().HandleAsync(new AddSyncScope(Guid.NewGuid(), "docs"), Token);

        var reply = result.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value;
        reply.Outcome.ShouldBe(CommandOutcome.Rejected);
        reply.Message!.ShouldContain("no longer exists");
    }

    [Fact]
    public async Task reject_a_scope_the_job_already_holds()
    {
        await using var host = DaemonTestHost.CreateWith(Provider());
        var job = await NewJobAsync(host);
        var handler = host.Services.GetRequiredService<AddSyncScopeHandler>();
        await handler.HandleAsync(new AddSyncScope(job.Id.Value, "docs"), Token);

        var result = await handler.HandleAsync(new AddSyncScope(job.Id.Value, "docs"), Token);

        result.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.Rejected);
    }

    [Fact]
    public async Task remove_a_scope_from_the_job()
    {
        await using var host = DaemonTestHost.CreateWith(Provider());
        var job = await NewJobAsync(host);
        await host.Services.GetRequiredService<AddSyncScopeHandler>().HandleAsync(new AddSyncScope(job.Id.Value, "docs"), Token);

        var result = await host.Services.GetRequiredService<RemoveSyncScopeHandler>().HandleAsync(new RemoveSyncScope(job.Id.Value, "docs"), Token);
        var listed = await host.Services.GetRequiredService<ISyncScopeStore>().ListAsync(job.Id, Token);

        result.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.Accepted);
        listed.ShouldBeOfType<Ok<IReadOnlyList<SyncScope>, StoreError>>().Value.ShouldBeEmpty();
    }

    [Fact]
    public async Task reject_removing_a_scope_the_job_does_not_hold()
    {
        await using var host = DaemonTestHost.CreateWith(Provider());
        var job = await NewJobAsync(host);

        var result = await host.Services.GetRequiredService<RemoveSyncScopeHandler>().HandleAsync(new RemoveSyncScope(job.Id.Value, "docs"), Token);

        var reply = result.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value;
        reply.Outcome.ShouldBe(CommandOutcome.Rejected);
        reply.Message!.ShouldContain("not selected");
    }

    [Fact]
    public async Task list_the_scopes_of_a_job_over_ipc()
    {
        await using var host = DaemonTestHost.CreateWith(Provider());
        var job = await NewJobAsync(host);
        await using var client = UnixSocketIpc.CreateClient(host.SocketPath);
        await host.StartAsync(Token);
        (await client.ConnectAsync(Token)).ShouldBeOfType<Ok<Unit, IpcError>>();

        await client.SendAsync(new AddSyncScope(job.Id.Value, "notes"), Token);
        await client.SendAsync(new AddSyncScope(job.Id.Value, "docs"), Token);
        var scopes = await client.QueryAsync(new GetSyncScopes(job.Id.Value), Token);
        await host.StopAsync(Token);

        scopes.ShouldBeOfType<Ok<SyncScopesView, IpcError>>().Value.Scopes.ShouldBe([new SyncScopeView("docs") { Path = "docs" }, new SyncScopeView("notes") { Path = "notes" }]);
    }

    [Fact]
    public async Task find_a_deep_folder_without_listing_the_drive_folder_by_folder()
    {
        var provider = new StubCloudProvider
        {
            ChildrenByParent = parent => parent.Value switch
            {
                "root" => ProviderFolders(("docs", "docs")),
                "docs" => ProviderFolders(("reports", "docs/reports")),
                _ => ProviderFolders()
            }
        };
        await using var host = DaemonTestHost.CreateWith(provider);
        var job = await NewJobAsync(host);

        await host.Services.GetRequiredService<AddSyncScopeHandler>().HandleAsync(new AddSyncScope(job.Id.Value, "reports"), Token);

        (await host.Services.GetRequiredService<ISyncScopeStore>().ListAsync(job.Id, Token)).ShouldBeOfType<Ok<IReadOnlyList<SyncScope>, StoreError>>().Value.ShouldBe([new SyncScope(job.Id, new RemoteItemId("reports"), new RelativePath("docs/reports"))]);
        provider.Parents.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false, "The folder or file was not found in the drive.")]
    [InlineData(true, "The folder or file could not be read.")]
    public async Task reject_a_folder_it_cannot_place_in_the_drive(bool unreachable, string reason)
    {
        var provider = new StubCloudProvider { ChildrenResult = unreachable ? new Fail<IReadOnlyList<ProviderItem>, ProviderError>(new Transient("offline")) : ProviderFolders() };
        await using var host = DaemonTestHost.CreateWith(provider);
        var job = await NewJobAsync(host);

        var result = await host.Services.GetRequiredService<AddSyncScopeHandler>().HandleAsync(new AddSyncScope(job.Id.Value, "docs"), Token);

        result.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Message!.ShouldContain(reason);
    }

    [Fact]
    public async Task exclude_and_reinclude_a_folder_under_an_included_parent()
    {
        var provider = new StubCloudProvider
        {
            ChildrenByParent = parent => parent.Value switch
            {
                "root" => ProviderFolders(("docs", "docs")),
                "docs" => ProviderFolders(("reports", "docs/reports")),
                _ => ProviderFolders()
            }
        };
        await using var host = DaemonTestHost.CreateWith(provider);
        var job = await NewJobAsync(host);
        await host.Services.GetRequiredService<AddSyncScopeHandler>().HandleAsync(new AddSyncScope(job.Id.Value, "docs"), Token);
        var handler = host.Services.GetRequiredService<SetSyncScopeSelectionHandler>();

        var excluded = await handler.HandleAsync(new SetSyncScopeSelection(job.Id.Value, "reports", false), Token);
        var excludedScopes = await host.Services.GetRequiredService<ISyncScopeStore>().ListAsync(job.Id, Token);
        var view = await host.Services.GetRequiredService<SyncScopesQuery>().HandleAsync(new GetSyncScopes(job.Id.Value), Token);

        excluded.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.Accepted);
        excludedScopes.ShouldBeOfType<Ok<IReadOnlyList<SyncScope>, StoreError>>().Value.ShouldBe([
            new SyncScope(job.Id, new RemoteItemId("docs"), new RelativePath("docs")),
            new SyncScope(job.Id, new RemoteItemId("reports"), new RelativePath("docs/reports")) { IsExcluded = true }
        ]);
        view.ShouldBeOfType<Ok<SyncScopesView, IpcError>>().Value.Scopes.ShouldContain(new SyncScopeView("reports") { Path = "docs/reports", IsExcluded = true });

        var included = await handler.HandleAsync(new SetSyncScopeSelection(job.Id.Value, "reports", true), Token);
        var includedScopes = await host.Services.GetRequiredService<ISyncScopeStore>().ListAsync(job.Id, Token);

        included.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.Accepted);
        includedScopes.ShouldBeOfType<Ok<IReadOnlyList<SyncScope>, StoreError>>().Value.ShouldBe([
            new SyncScope(job.Id, new RemoteItemId("docs"), new RelativePath("docs"))
        ]);
    }

    [Fact]
    public async Task select_and_deselect_a_single_file_of_an_unsynced_folder()
    {
        await using var host = DaemonTestHost.CreateWith(FileProvider());
        var job = await NewJobAsync(host);
        var handler = host.Services.GetRequiredService<SetSyncScopeSelectionHandler>();

        var selected = await handler.HandleAsync(new SetSyncScopeSelection(job.Id.Value, "report", true), Token);
        var scopes = await ScopesAsync(host, job);
        var deselected = await handler.HandleAsync(new SetSyncScopeSelection(job.Id.Value, "report", false), Token);

        selected.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.Accepted);
        scopes.ShouldBe([new SyncScope(job.Id, new RemoteItemId("report"), new RelativePath("docs/report.txt")) { IsFile = true }]);
        deselected.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.Accepted);
        (await ScopesAsync(host, job)).ShouldBeEmpty();
    }

    [Fact]
    public async Task exclude_a_single_file_of_a_synced_folder()
    {
        await using var host = DaemonTestHost.CreateWith(FileProvider());
        var job = await NewJobAsync(host);
        await host.Services.GetRequiredService<AddSyncScopeHandler>().HandleAsync(new AddSyncScope(job.Id.Value, "docs"), Token);

        await host.Services.GetRequiredService<SetSyncScopeSelectionHandler>().HandleAsync(new SetSyncScopeSelection(job.Id.Value, "report", false), Token);

        (await ScopesAsync(host, job)).ShouldContain(new SyncScope(job.Id, new RemoteItemId("report"), new RelativePath("docs/report.txt")) { IsExcluded = true, IsFile = true });
    }

    [Fact]
    public async Task add_a_single_file_when_the_job_is_created()
    {
        await using var host = DaemonTestHost.CreateWith(FileProvider());
        var job = await NewJobAsync(host);

        await host.Services.GetRequiredService<AddSyncScopeHandler>().HandleAsync(new AddSyncScope(job.Id.Value, "report"), Token);

        (await ScopesAsync(host, job)).ShouldBe([new SyncScope(job.Id, new RemoteItemId("report"), new RelativePath("docs/report.txt")) { IsFile = true }]);
    }

    [Fact]
    public async Task include_a_file_again_whose_excluded_copy_was_replaced_under_a_new_id()
    {
        await using var host = DaemonTestHost.CreateWith(FileProvider());
        var job = await NewJobAsync(host);
        var store = host.Services.GetRequiredService<ISyncScopeStore>();
        await store.AddAsync(new SyncScope(job.Id, new RemoteItemId("docs"), new RelativePath("docs")), Token);
        await store.AddAsync(new SyncScope(job.Id, new RemoteItemId("old-report"), new RelativePath("docs/report.txt")) { IsExcluded = true, IsFile = true }, Token);

        var result = await host.Services.GetRequiredService<SetSyncScopeSelectionHandler>().HandleAsync(new SetSyncScopeSelection(job.Id.Value, "report", true), Token);

        result.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.Accepted);
        (await ScopesAsync(host, job)).ShouldHaveSingleItem().RemoteRootId.ShouldBe(new RemoteItemId("docs"));
    }

    [Fact]
    public async Task discard_pending_operations_when_a_scope_is_deselected()
    {
        var provider = new StubCloudProvider
        {
            ChildrenByParent = parent => parent.Value switch
            {
                "root" => ProviderFolders(("docs", "docs")),
                "docs" => ProviderFolders(("reports", "docs/reports")),
                _ => ProviderFolders()
            }
        };
        await using var host = DaemonTestHost.CreateWith(provider);
        var job = await NewJobAsync(host);
        var scope = new SyncScope(job.Id, new RemoteItemId("docs"), new RelativePath("docs"));
        (await host.Services.GetRequiredService<ISyncScopeStore>().AddAsync(scope, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        (await host.Services.GetRequiredService<IItemIndexStore>().SavePageAsync(scope,
        [
            new ProviderItem(new RemoteItemId("report"), new RelativePath("docs/reports/2026/file.txt"), ItemType.File, 1, DateTimeOffset.UnixEpoch),
            new ProviderItem(new RemoteItemId("note"), new RelativePath("docs/notes.txt"), ItemType.File, 1, DateTimeOffset.UnixEpoch)
        ], CrawlCheckpoint.None, DateTimeOffset.UnixEpoch, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        var items = (await host.Services.GetRequiredService<IItemStateStore>().ListAsync(job.Id, Token)).ShouldBeOfType<Ok<IReadOnlyList<StoredItem>, StoreError>>().Value;
        var operations = items.Select(item => new Operation(
            new OperationId(Guid.NewGuid()),
            job.Id,
            item.ItemId,
            OperationType.UploadFile,
            OperationPriority.Background,
            OperationStatus.Pending,
            0,
            DateTimeOffset.UnixEpoch,
            null,
            DateTimeOffset.UnixEpoch)).ToList();
        var operationStore = host.Services.GetRequiredService<IOperationStore>();
        foreach (var operation in operations) (await operationStore.EnqueueAsync(operation, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();

        var result = await host.Services.GetRequiredService<SetSyncScopeSelectionHandler>().HandleAsync(new SetSyncScopeSelection(job.Id.Value, "reports", false), Token);
        var remaining = (await operationStore.ListAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<Operation>, StoreError>>().Value;

        result.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.Accepted);
        remaining.Select(operation => operation.Id).ShouldBe([operations.Single(operation => items.Single(item => item.ItemId == operation.ItemId).Path.Value == "docs/notes.txt").Id]);
    }

    [Fact]
    public async Task honour_cancellation()
    {
        await using var host = DaemonTestHost.CreateWith(Provider());
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => host.Services.GetRequiredService<AddSyncScopeHandler>().HandleAsync(new AddSyncScope(Guid.NewGuid(), "docs"), cancelled.Token));
        await Should.ThrowAsync<OperationCanceledException>(() => host.Services.GetRequiredService<RemoveSyncScopeHandler>().HandleAsync(new RemoveSyncScope(Guid.NewGuid(), "docs"), cancelled.Token));
        await Should.ThrowAsync<OperationCanceledException>(() => host.Services.GetRequiredService<SyncScopesQuery>().HandleAsync(new GetSyncScopes(Guid.NewGuid()), cancelled.Token));
        await Should.ThrowAsync<OperationCanceledException>(() => host.Services.GetRequiredService<SyncJobsQuery>().HandleAsync(new GetSyncJobs(), cancelled.Token));
    }

    private static async Task<IReadOnlyList<SyncScope>> ScopesAsync(DaemonTestHost host, SyncJob job)
        => (await host.Services.GetRequiredService<ISyncScopeStore>().ListAsync(job.Id, Token)).ShouldBeOfType<Ok<IReadOnlyList<SyncScope>, StoreError>>().Value;

    private static StubCloudProvider FileProvider() => new()
    {
        ChildrenResult = new Ok<IReadOnlyList<ProviderItem>, ProviderError>(
        [
            StubCloudProvider.Folder("docs", "docs"),
            new ProviderItem(new RemoteItemId("report"), new RelativePath("docs/report.txt"), ItemType.File, 1, DateTimeOffset.UnixEpoch)
        ])
    };

    private static StubCloudProvider Provider() => new() { ChildrenResult = Folders() };

    private static Ok<IReadOnlyList<ProviderItem>, ProviderError> Folders()
        => new([new ProviderItem(new RemoteItemId("docs"), new RelativePath("docs"), ItemType.Folder, 0, DateTimeOffset.UnixEpoch), new ProviderItem(new RemoteItemId("notes"), new RelativePath("notes"), ItemType.Folder, 0, DateTimeOffset.UnixEpoch)]);

    private static Ok<IReadOnlyList<ProviderItem>, ProviderError> ProviderFolders(params (string Id, string Path)[] folders)
        => new([.. folders.Select(folder => StubCloudProvider.Folder(folder.Id, folder.Path))]);

    private async Task<SyncJob> NewJobAsync(DaemonTestHost host)
    {
        var account = await host.AddAccountAsync("id", AccountStatus.Connected, Token);

        return await host.AddJobAsync(account, localRoot, Token);
    }

    private static async Task<CrawlCheckpoint> CompletedAsync(DaemonTestHost host, SyncScope scope)
    {
        var store = host.Services.GetRequiredService<IItemIndexStore>();
        var deadline = DateTimeOffset.UtcNow.AddSeconds(10);
        var checkpoint = CrawlCheckpoint.None;

        while (!checkpoint.Completed && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(20, Token);
            checkpoint = (await store.GetCheckpointAsync(scope, Token)).ShouldBeOfType<Ok<CrawlCheckpoint, StoreError>>().Value;
        }

        return checkpoint;
    }
}
