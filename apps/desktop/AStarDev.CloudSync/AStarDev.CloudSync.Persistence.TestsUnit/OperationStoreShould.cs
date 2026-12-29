using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AStarDev.CloudSync.Persistence.TestsUnit;

public sealed class OperationStoreShould
{
    private static readonly DateTimeOffset Start = new(2026, 11, 22, 0, 0, 0, TimeSpan.Zero);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task list_only_the_newest_operations_in_the_asked_statuses()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = (await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge)).Id;
        var store = host.Services.GetRequiredService<IOperationStore>();
        var oldPending = NewOperation(job, OperationStatus.Pending, Start);
        var running = NewOperation(job, OperationStatus.Running, Start.AddMinutes(1));
        var newPending = NewOperation(job, OperationStatus.Pending, Start.AddMinutes(2));
        var completed = NewOperation(job, OperationStatus.Completed, Start.AddMinutes(3));
        await EnqueueAsync(store, oldPending, running, newPending, completed);

        var listed = await store.ListNewestAsync([OperationStatus.Pending, OperationStatus.Running], 2, Token);

        listed.ShouldBeOfType<Ok<IReadOnlyList<Operation>, StoreError>>().Value.Select(operation => operation.Id).ShouldBe([newPending.Id, running.Id]);
    }

    [Fact]
    public async Task list_each_busy_item_once_and_tell_whether_a_job_has_any_operation()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = (await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge)).Id;
        var store = host.Services.GetRequiredService<IOperationStore>();
        var twice = new ItemId(Guid.NewGuid());
        await EnqueueAsync(store, NewOperation(job, twice, OperationStatus.Pending, Start), NewOperation(job, twice, OperationStatus.DeadLetter, Start), NewOperation(job, OperationStatus.Completed, Start));

        var listed = await store.ListItemIdsAsync(job, [OperationStatus.Pending, OperationStatus.DeadLetter], Token);

        listed.ShouldBeOfType<Ok<IReadOnlyList<ItemId>, StoreError>>().Value.ShouldBe([twice]);
        (await store.HasAnyAsync(job, Token)).ShouldBeOfType<Ok<bool, StoreError>>().Value.ShouldBeTrue();
        (await store.HasAnyAsync(new SyncJobId(Guid.NewGuid()), Token)).ShouldBeOfType<Ok<bool, StoreError>>().Value.ShouldBeFalse();
    }

    [Fact]
    public async Task keep_the_most_recently_finished_operations_placing_untimed_ones_by_creation()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = (await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge)).Id;
        var store = host.Services.GetRequiredService<IOperationStore>();
        var queuedFirstFinishedLast = NewOperation(job, OperationStatus.Completed, Start) with { FinishedUtc = Start.AddMinutes(9) };
        var withoutFinishTime = NewOperation(job, OperationStatus.Completed, Start.AddMinutes(5));
        var finishedEarlier = NewOperation(job, OperationStatus.DeadLetter, Start.AddMinutes(1)) with { FinishedUtc = Start.AddMinutes(3).ToOffset(TimeSpan.FromHours(5)) };
        var overTheLimit = NewOperation(job, OperationStatus.Completed, Start.AddMinutes(2));
        await EnqueueAsync(store, overTheLimit, finishedEarlier, withoutFinishTime, queuedFirstFinishedLast);

        var listed = await store.ListLatestFinishedAsync([OperationStatus.Completed, OperationStatus.DeadLetter], string.Empty, 3, Token);

        listed.ShouldBeOfType<Ok<IReadOnlyList<Operation>, StoreError>>().Value.Select(operation => operation.Id).ShouldBe([queuedFirstFinishedLast.Id, withoutFinishTime.Id, finishedEarlier.Id]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task record_when_an_operation_completes_or_is_dead_lettered(bool deadLettered)
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = (await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge)).Id;
        var store = host.Services.GetRequiredService<IOperationStore>();
        var operation = NewOperation(job, OperationStatus.Running, Start);
        await EnqueueAsync(store, operation);
        var before = DateTimeOffset.UtcNow;

        var result = deadLettered ? await store.FailAsync(operation.Id, "forbidden", null, Token) : await store.CompleteAsync(operation.Id, Token);

        result.ShouldBeOfType<Ok<Unit, StoreError>>();
        (await SingleAsync(store)).FinishedUtc.ShouldNotBeNull().ShouldBeInRange(before, DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task record_no_finish_time_for_an_attempt_that_will_be_retried()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = (await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge)).Id;
        var store = host.Services.GetRequiredService<IOperationStore>();
        var operation = NewOperation(job, OperationStatus.Running, Start);
        await EnqueueAsync(store, operation);

        await store.FailAsync(operation.Id, "busy", Start.AddMinutes(1), Token);

        (await SingleAsync(store)).FinishedUtc.ShouldBeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task clear_the_finish_time_of_a_requeued_dead_letter(bool all)
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = (await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge)).Id;
        var store = host.Services.GetRequiredService<IOperationStore>();
        var operation = NewOperation(job, OperationStatus.DeadLetter, Start) with { FinishedUtc = Start.AddMinutes(1) };
        await EnqueueAsync(store, operation);

        var result = all ? await store.RequeueAllDeadLettersAsync(1, Token) : await store.RequeueDeadLetterAsync(operation.Id, Token);

        result.ShouldBeOfType<Ok<Unit, StoreError>>();
        (await SingleAsync(store)).FinishedUtc.ShouldBeNull();
    }

    [Fact]
    public async Task list_operations_created_one_tick_apart_in_creation_order()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = (await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge)).Id;
        var store = host.Services.GetRequiredService<IOperationStore>();
        var first = NewOperation(job, OperationStatus.Pending, Start);
        var second = NewOperation(job, OperationStatus.Pending, Start.AddTicks(1));
        await EnqueueAsync(store, second, first);

        var listed = await store.ListAsync(Token);

        listed.ShouldBeOfType<Ok<IReadOnlyList<Operation>, StoreError>>().Value.Select(operation => operation.Id).ShouldBe([first.Id, second.Id]);
    }

    [Fact]
    public async Task list_the_newest_of_operations_created_one_tick_apart_first()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = (await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge)).Id;
        var store = host.Services.GetRequiredService<IOperationStore>();
        var first = NewOperation(job, OperationStatus.Pending, Start);
        var second = NewOperation(job, OperationStatus.Pending, Start.AddTicks(1));
        await EnqueueAsync(store, first, second);

        var listed = await store.ListNewestAsync([OperationStatus.Pending], 2, Token);

        listed.ShouldBeOfType<Ok<IReadOnlyList<Operation>, StoreError>>().Value.Select(operation => operation.Id).ShouldBe([second.Id, first.Id]);
    }

    [Fact]
    public async Task claim_the_older_of_operations_created_one_tick_apart_first()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = (await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge)).Id;
        var store = host.Services.GetRequiredService<IOperationStore>();
        var first = NewOperation(job, OperationStatus.Pending, Start);
        var second = NewOperation(job, OperationStatus.Pending, Start.AddTicks(1));
        await EnqueueAsync(store, second, first);

        var claimed = await store.ClaimNextAsync(Start.AddTicks(1), 1, Token);

        claimed.ShouldBeOfType<Ok<IReadOnlyList<Operation>, StoreError>>().Value.Select(operation => operation.Id).ShouldBe([first.Id]);
    }

    [Fact]
    public async Task not_claim_an_operation_due_one_tick_after_now()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = (await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge)).Id;
        var store = host.Services.GetRequiredService<IOperationStore>();
        await EnqueueAsync(store, NewOperation(job, OperationStatus.Pending, Start.AddTicks(1)));

        var claimed = await store.ClaimNextAsync(Start, 1, Token);

        claimed.ShouldBeOfType<Ok<IReadOnlyList<Operation>, StoreError>>().Value.ShouldBeEmpty();
    }

    [Fact]
    public async Task list_only_the_operations_of_the_job_in_the_asked_statuses()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = (await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge)).Id;
        var otherAccount = new Account(new AccountId(Guid.NewGuid()), "OneDrive", "bob@example.com", "acct-2", DateTimeOffset.UnixEpoch);
        (await host.Services.GetRequiredService<IAccountStore>().AddAsync(otherAccount, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        var otherJob = SyncJobStoreShould.NewJob(otherAccount.Id, BootstrapMode.Merge);
        (await host.Services.GetRequiredService<ISyncJobStore>().AddAsync(otherJob, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        var store = host.Services.GetRequiredService<IOperationStore>();
        var pending = NewOperation(job, OperationStatus.Pending, Start);
        var deadLetter = NewOperation(job, OperationStatus.DeadLetter, Start.AddMinutes(1));
        var completed = NewOperation(job, OperationStatus.Completed, Start.AddMinutes(2));
        var otherPending = NewOperation(otherJob.Id, OperationStatus.Pending, Start.AddMinutes(3));
        await EnqueueAsync(store, pending, deadLetter, completed, otherPending);

        var listed = await store.ListAsync(job, [OperationStatus.Pending, OperationStatus.DeadLetter], Token);

        listed.ShouldBeOfType<Ok<IReadOnlyList<Operation>, StoreError>>().Value.Select(operation => operation.Id).ShouldBe([pending.Id, deadLetter.Id], ignoreOrder: true);
    }

    [Fact]
    public async Task count_the_operations_of_each_job_by_status()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = (await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge)).Id;
        var store = host.Services.GetRequiredService<IOperationStore>();
        await EnqueueAsync(store, NewOperation(job, OperationStatus.Pending, Start), NewOperation(job, OperationStatus.Pending, Start), NewOperation(job, OperationStatus.Completed, Start));

        var counts = await store.CountByJobAndStatusAsync(Token);

        var ofJob = counts.ShouldBeOfType<Ok<IReadOnlyDictionary<SyncJobId, IReadOnlyDictionary<OperationStatus, int>>, StoreError>>().Value[job];
        ofJob[OperationStatus.Pending].ShouldBe(2);
        ofJob[OperationStatus.Completed].ShouldBe(1);
        ofJob.ContainsKey(OperationStatus.Running).ShouldBeFalse();
    }

    [Fact]
    public async Task prune_only_completed_operations_created_before_the_cutoff()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = (await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge)).Id;
        var store = host.Services.GetRequiredService<IOperationStore>();
        var oldCompleted = NewOperation(job, OperationStatus.Completed, Start);
        var oldFailed = NewOperation(job, OperationStatus.DeadLetter, Start);
        var oldPending = NewOperation(job, OperationStatus.Pending, Start);
        var freshCompleted = NewOperation(job, OperationStatus.Completed, Start.AddDays(2));
        await EnqueueAsync(store, oldCompleted, oldFailed, oldPending, freshCompleted);

        var pruned = await store.PruneCompletedAsync(Start.AddDays(1), Token);
        var left = (await store.ListAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<Operation>, StoreError>>().Value;

        pruned.ShouldBeOfType<Ok<int, StoreError>>().Value.ShouldBe(1);
        left.Select(operation => operation.Id).ShouldBe([oldFailed.Id, oldPending.Id, freshCompleted.Id], ignoreOrder: true);
    }

    [Fact]
    public async Task discard_only_pending_operations_in_a_deselected_folder_subtree()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = (await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge)).Id;
        var scope = new SyncScope(job, new RemoteItemId("docs"), new RelativePath("docs"));
        var scopes = host.Services.GetRequiredService<ISyncScopeStore>();
        (await scopes.AddAsync(scope, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        var items = new[]
        {
            new ProviderItem(new RemoteItemId("nested"), new RelativePath("docs/reports/2026/file.txt"), ItemType.File, 1, Start),
            new ProviderItem(new RemoteItemId("prefix"), new RelativePath("docs/reports-old/file.txt"), ItemType.File, 1, Start),
            new ProviderItem(new RemoteItemId("sibling"), new RelativePath("docs/notes.txt"), ItemType.File, 1, Start)
        };
        (await host.Services.GetRequiredService<IItemIndexStore>().SavePageAsync(scope, items, CrawlCheckpoint.None, Start, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        var storedItems = (await host.Services.GetRequiredService<IItemStateStore>().ListAsync(job, Token)).ShouldBeOfType<Ok<IReadOnlyList<StoredItem>, StoreError>>().Value;
        var store = host.Services.GetRequiredService<IOperationStore>();
        var pending = storedItems.ToDictionary(item => item.Path.Value, item => NewOperation(job, item.ItemId, OperationStatus.Pending, Start));
        var running = NewOperation(job, storedItems.Single(item => item.Path.Value == "docs/reports/2026/file.txt").ItemId, OperationStatus.Running, Start.AddMinutes(1));
        await EnqueueAsync(store, [.. pending.Values, running]);

        var pruned = await host.Services.GetRequiredService<IOperationQueuePruner>().DiscardPendingInSubtreeAsync(job, new RelativePath("docs/reports"), Token);
        var left = (await store.ListAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<Operation>, StoreError>>().Value;

        pruned.ShouldBeOfType<Ok<int, StoreError>>().Value.ShouldBe(1);
        left.Select(operation => operation.Id).ShouldBe([pending["docs/reports-old/file.txt"].Id, pending["docs/notes.txt"].Id, running.Id], ignoreOrder: true);

        var rootPruned = await host.Services.GetRequiredService<IOperationQueuePruner>().DiscardPendingInSubtreeAsync(job, new RelativePath(string.Empty), Token);
        var afterRootPrune = (await store.ListAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<Operation>, StoreError>>().Value;

        rootPruned.ShouldBeOfType<Ok<int, StoreError>>().Value.ShouldBe(2);
        afterRootPrune.Select(operation => operation.Id).ShouldBe([running.Id]);
    }

    [Fact]
    public async Task discard_the_staged_baselines_of_the_operations_a_deselected_folder_drops_and_keep_the_others()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = (await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge)).Id;
        var scope = new SyncScope(job, new RemoteItemId("docs"), new RelativePath("docs"));
        (await host.Services.GetRequiredService<ISyncScopeStore>().AddAsync(scope, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        var items = new[]
        {
            new ProviderItem(new RemoteItemId("inside"), new RelativePath("docs/reports/file.txt"), ItemType.File, 1, Start),
            new ProviderItem(new RemoteItemId("outside"), new RelativePath("docs/notes.txt"), ItemType.File, 1, Start)
        };
        (await host.Services.GetRequiredService<IItemIndexStore>().SavePageAsync(scope, items, CrawlCheckpoint.None, Start, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        var storedItems = (await host.Services.GetRequiredService<IItemStateStore>().ListAsync(job, Token)).ShouldBeOfType<Ok<IReadOnlyList<StoredItem>, StoreError>>().Value;
        var inside = storedItems.Single(item => item.Path.Value == "docs/reports/file.txt").ItemId;
        var outside = storedItems.Single(item => item.Path.Value == "docs/notes.txt").ItemId;
        var dropped = NewOperation(job, inside, OperationStatus.Pending, Start);
        var running = NewOperation(job, inside, OperationStatus.Running, Start);
        var elsewhere = NewOperation(job, outside, OperationStatus.Pending, Start);
        await EnqueueAsync(host.Services.GetRequiredService<IOperationStore>(), dropped, running, elsewhere);
        foreach (var operation in new[] { dropped, running, elsewhere })
            (await host.Services.GetRequiredService<IKnownSnapshotStore>().StageAsync(job, operation.Id, operation.ItemId, null, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();

        var discarded = await host.Services.GetRequiredService<IOperationQueuePruner>().DiscardPendingInSubtreeAsync(job, new RelativePath("docs/reports"), Token);

        discarded.ShouldBeOfType<Ok<int, StoreError>>().Value.ShouldBe(1);
        await using var context = await host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);
        (await context.StagedKnownSnapshots.Select(row => row.OperationId).ToListAsync(Token)).ShouldBe([running.Id, elsewhere.Id], ignoreOrder: true);
    }

    [Fact]
    public async Task prune_completed_operations_with_the_saved_retention_through_the_pruning_service()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = (await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge)).Id;
        var store = host.Services.GetRequiredService<IOperationStore>();
        var now = TimeProvider.System.GetUtcNow();
        var old = NewOperation(job, OperationStatus.Completed, now.AddDays(-31));
        var fresh = NewOperation(job, OperationStatus.Completed, now.AddDays(-1));
        await EnqueueAsync(store, old, fresh);

        await host.Services.GetServices<IHostedService>().OfType<OperationPruningService>().Single().PruneOnceAsync(Token);
        var left = (await store.ListAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<Operation>, StoreError>>().Value;

        left.Select(operation => operation.Id).ShouldBe([fresh.Id]);
    }

    [Fact]
    public async Task honour_cancellation_of_the_filtered_reads_and_the_prune()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var store = host.Services.GetRequiredService<IOperationStore>();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => store.ListNewestAsync([OperationStatus.Pending], 1, cancelled.Token));
        await Should.ThrowAsync<OperationCanceledException>(() => store.ListAsync(new SyncJobId(Guid.NewGuid()), [OperationStatus.Pending], cancelled.Token));
        await Should.ThrowAsync<OperationCanceledException>(() => store.CountByJobAndStatusAsync(cancelled.Token));
        await Should.ThrowAsync<OperationCanceledException>(() => store.PruneCompletedAsync(Start, cancelled.Token));
        await Should.ThrowAsync<OperationCanceledException>(() => host.Services.GetRequiredService<IOperationQueuePruner>().DiscardPendingInSubtreeAsync(new SyncJobId(Guid.NewGuid()), new RelativePath("docs"), cancelled.Token));
        await Should.ThrowAsync<OperationCanceledException>(() => store.ThrottleAsync(new OperationId(Guid.NewGuid()), "rate limited", Start, cancelled.Token));
    }

    [Fact]
    public async Task report_an_operation_that_is_not_running_when_throttling_it()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var id = new OperationId(Guid.NewGuid());

        var result = await host.Services.GetRequiredService<IOperationStore>().ThrottleAsync(id, "rate limited", Start, Token);

        result.ShouldBeOfType<Fail<Unit, StoreError>>().Error.ShouldBe(new OperationNotRunning(id));
    }

    [Fact]
    public async Task discard_the_staged_baseline_of_a_discarded_dead_letter_only()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var store = host.Services.GetRequiredService<IOperationStore>();
        var (dead, others) = await StageDeadLettersAndOthersAsync(host);

        var result = await store.DiscardDeadLetterAsync(dead[0].Id, Token);

        result.ShouldBeOfType<Ok<Unit, StoreError>>();
        (await StagedAsync(host)).ShouldBe([dead[1].Id, .. others.Select(operation => operation.Id)], ignoreOrder: true);
        (await CommittedAsync(host)).ShouldBe([dead[0].ItemId]);
    }

    [Fact]
    public async Task discard_the_staged_baselines_of_all_discarded_dead_letters_only()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var store = host.Services.GetRequiredService<IOperationStore>();
        var (dead, others) = await StageDeadLettersAndOthersAsync(host);

        var result = await store.DiscardAllDeadLettersAsync(2, Token);

        result.ShouldBeOfType<Ok<Unit, StoreError>>();
        (await StagedAsync(host)).ShouldBe(others.Select(operation => operation.Id), ignoreOrder: true);
        (await CommittedAsync(host)).ShouldBe([dead[0].ItemId]);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public async Task keep_every_operation_and_staged_baseline_when_the_dead_letter_count_differs(int expected)
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var store = host.Services.GetRequiredService<IOperationStore>();
        var (dead, others) = await StageDeadLettersAndOthersAsync(host);
        var all = dead.Concat(others).Select(operation => operation.Id).ToList();

        var result = await store.DiscardAllDeadLettersAsync(expected, Token);

        result.ShouldBeOfType<Fail<Unit, StoreError>>().Error.Value.ShouldBe(new DeadLetterCountChanged(expected, 2));
        (await store.ListAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<Operation>, StoreError>>().Value.Select(operation => operation.Id).ShouldBe(all, ignoreOrder: true);
        (await StagedAsync(host)).ShouldBe(all, ignoreOrder: true);
    }

    [Fact]
    public async Task keep_the_staged_baseline_of_an_operation_that_is_not_dead_lettered_when_discarding_it_fails()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var store = host.Services.GetRequiredService<IOperationStore>();
        var (dead, others) = await StageDeadLettersAndOthersAsync(host);

        var result = await store.DiscardDeadLetterAsync(others[0].Id, Token);

        result.ShouldBeOfType<Fail<Unit, StoreError>>().Error.Value.ShouldBe(new OperationNotDeadLettered(others[0].Id));
        (await StagedAsync(host)).ShouldBe(dead.Concat(others).Select(operation => operation.Id), ignoreOrder: true);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task keep_the_staged_baselines_of_retried_dead_letters(bool all)
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var store = host.Services.GetRequiredService<IOperationStore>();
        var (dead, others) = await StageDeadLettersAndOthersAsync(host);

        var result = all ? await store.RequeueAllDeadLettersAsync(2, Token) : await store.RequeueDeadLetterAsync(dead[0].Id, Token);

        result.ShouldBeOfType<Ok<Unit, StoreError>>();
        (await StagedAsync(host)).ShouldBe(dead.Concat(others).Select(operation => operation.Id), ignoreOrder: true);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task resolve_every_dead_letter_when_the_expected_count_matches(bool requeue)
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = (await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge)).Id;
        var store = host.Services.GetRequiredService<IOperationStore>();
        var completed = NewOperation(job, OperationStatus.Completed, Start);
        var dead = new[] { NewOperation(job, OperationStatus.DeadLetter, Start) with { Attempts = 5 }, NewOperation(job, OperationStatus.DeadLetter, Start) with { Attempts = 5 } };
        await EnqueueAsync(store, [completed, .. dead]);

        var result = requeue ? await store.RequeueAllDeadLettersAsync(2, Token) : await store.DiscardAllDeadLettersAsync(2, Token);

        result.ShouldBeOfType<Ok<Unit, StoreError>>();
        var left = (await store.ListAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<Operation>, StoreError>>().Value;
        left.Single(operation => operation.Id == completed.Id).Status.ShouldBe(OperationStatus.Completed);
        left.Where(operation => operation.Id != completed.Id).Select(operation => (operation.Status, operation.Attempts))
            .ShouldBe(requeue ? [(OperationStatus.Pending, 0), (OperationStatus.Pending, 0)] : []);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(true, 3)]
    [InlineData(false, 1)]
    [InlineData(false, 3)]
    public async Task change_no_dead_letter_when_the_expected_count_differs(bool requeue, int expected)
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = (await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge)).Id;
        var store = host.Services.GetRequiredService<IOperationStore>();
        await EnqueueAsync(store, NewOperation(job, OperationStatus.DeadLetter, Start), NewOperation(job, OperationStatus.DeadLetter, Start));

        var result = requeue ? await store.RequeueAllDeadLettersAsync(expected, Token) : await store.DiscardAllDeadLettersAsync(expected, Token);

        result.ShouldBeOfType<Fail<Unit, StoreError>>().Error.Value.ShouldBe(new DeadLetterCountChanged(expected, 2));
        (await store.ListAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<Operation>, StoreError>>().Value.Select(operation => operation.Status).ShouldBe([OperationStatus.DeadLetter, OperationStatus.DeadLetter]);
    }

    [Fact]
    public async Task tell_when_the_last_operation_was_queued_from_the_index_alone()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = (await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge)).Id;
        var store = host.Services.GetRequiredService<IOperationStore>();
        var none = await store.LatestCreatedUtcAsync(Token);
        await EnqueueAsync(store, NewOperation(job, OperationStatus.Completed, Start.AddMinutes(3)), NewOperation(job, OperationStatus.Pending, Start));

        var latest = await store.LatestCreatedUtcAsync(Token);

        none.ShouldBeOfType<Ok<Option<DateTimeOffset>, StoreError>>().Value.ShouldBe(Option.None<DateTimeOffset>());
        latest.ShouldBeOfType<Ok<Option<DateTimeOffset>, StoreError>>().Value.ShouldBe(Option.Some(Start.AddMinutes(3)));
        await using var context = await ContextAsync(host);
        (await PlanAsync(context, OperationStore.NewestCreated(context))).ShouldBe(["SCAN o USING COVERING INDEX IX_Operations_CreatedUtc"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("docs")]
    public async Task walk_finished_history_in_finish_order_without_sorting(string pathText)
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        await using var context = await ContextAsync(host);

        var plan = await PlanAsync(context, OperationStore.LatestFinished(context, [OperationStatus.Completed, OperationStatus.DeadLetter], pathText, 10));

        plan.ShouldContain("SCAN o USING INDEX IX_Operations_FinishedOrCreatedUtc");
        plan.ShouldNotContain(step => step.Contains("TEMP B-TREE"));
    }

    [Fact]
    public async Task seek_rare_statuses_by_status_instead_of_walking_all_history()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        await using var context = await ContextAsync(host);

        var plan = await PlanAsync(context, OperationStore.LatestFinished(context, [OperationStatus.DeadLetter], string.Empty, 10));

        plan.ShouldContain(step => step.StartsWith("SEARCH o USING INDEX IX_Operations_Status_Priority_CreatedUtc (Status=?)"));
    }

    private static Task<CloudSyncDbContext> ContextAsync(PersistenceTestHost host) => host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);

    private static async Task<List<string>> PlanAsync<T>(CloudSyncDbContext context, IQueryable<T> query)
    {
        await using var command = query.CreateDbCommand();
        command.CommandText = "EXPLAIN QUERY PLAN " + command.CommandText;
        await context.Database.OpenConnectionAsync(Token);
        var plan = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(Token);
        while (await reader.ReadAsync(Token))
            plan.Add(reader.GetString(3));

        return plan;
    }

    private static Operation NewOperation(SyncJobId job, OperationStatus status, DateTimeOffset createdUtc)
        => new(new OperationId(Guid.NewGuid()), job, new ItemId(Guid.NewGuid()), OperationType.UploadFile, OperationPriority.Background, status, 0, createdUtc, null, createdUtc);

    private static Operation NewOperation(SyncJobId job, ItemId itemId, OperationStatus status, DateTimeOffset createdUtc)
        => new(new OperationId(Guid.NewGuid()), job, itemId, OperationType.UploadFile, OperationPriority.Background, status, 0, createdUtc, null, createdUtc);

    private static async Task<Operation> SingleAsync(IOperationStore store)
        => (await store.ListAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<Operation>, StoreError>>().Value.ShouldHaveSingleItem();

    // Two dead letters and two other operations, each with a staged baseline; the item of the first dead letter also has a committed one.
    private static async Task<(Operation[] Dead, Operation[] Others)> StageDeadLettersAndOthersAsync(PersistenceTestHost host)
    {
        var job = (await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge)).Id;
        var dead = new[] { NewOperation(job, OperationStatus.DeadLetter, Start), NewOperation(job, OperationStatus.DeadLetter, Start) };
        var others = new[] { NewOperation(job, OperationStatus.Pending, Start), NewOperation(job, OperationStatus.Running, Start) };
        var snapshots = host.Services.GetRequiredService<IKnownSnapshotStore>();
        var earlier = new OperationId(Guid.NewGuid());
        (await snapshots.StageAsync(job, earlier, dead[0].ItemId, new KnownSnapshot(new RelativePath("a.txt"), 1, Start, null, null), Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        (await snapshots.CommitAsync(earlier, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        await EnqueueAsync(host.Services.GetRequiredService<IOperationStore>(), [.. dead, .. others]);
        foreach (var operation in dead.Concat(others)) (await snapshots.StageAsync(job, operation.Id, operation.ItemId, null, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();

        return (dead, others);
    }

    private static async Task<List<OperationId>> StagedAsync(PersistenceTestHost host)
    {
        await using var context = await ContextAsync(host);

        return await context.StagedKnownSnapshots.Select(row => row.OperationId).ToListAsync(Token);
    }

    private static async Task<List<ItemId>> CommittedAsync(PersistenceTestHost host)
    {
        await using var context = await ContextAsync(host);

        return await context.KnownSnapshots.Select(row => row.ItemId).ToListAsync(Token);
    }

    private static async Task EnqueueAsync(IOperationStore store, params Operation[] operations)
    {
        foreach (var operation in operations) (await store.EnqueueAsync(operation, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
    }
}
