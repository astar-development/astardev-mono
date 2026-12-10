using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.TestsIntegration;

[Collection("Operation scheduler metrics")]
public sealed class OperationQueueShould
{
    private static readonly DateTimeOffset Start = new(2026, 11, 22, 0, 0, 0, TimeSpan.Zero);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task never_run_two_operations_for_one_item_at_once()
    {
        await using var host = DatabaseTestHost.Create();
        var job = await SeedJobAsync(host);
        var store = host.Services.GetRequiredService<IOperationStore>();
        var item = new ItemId(Guid.NewGuid());
        var first = NewOperation(job, item, OperationPriority.Background, 0);
        var second = NewOperation(job, item, OperationPriority.Background, 1);
        await EnqueueAsync(store, first, second);

        var claims = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => store.ClaimNextAsync(Start.AddHours(1), 5, Token)));
        var claimed = claims.SelectMany(Claimed).ToList();
        var whileRunning = Claimed(await store.ClaimNextAsync(Start.AddHours(1), 5, Token));
        (await store.CompleteAsync(first.Id, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        var afterComplete = Claimed(await store.ClaimNextAsync(Start.AddHours(1), 5, Token));

        claimed.Select(operation => operation.Id).ShouldBe([first.Id]);
        whileRunning.ShouldBeEmpty();
        afterComplete.Select(operation => operation.Id).ShouldBe([second.Id]);
    }

    [Fact]
    public async Task never_run_more_operations_for_an_account_than_its_limit()
    {
        await using var host = DatabaseTestHost.Create();
        var job = await SeedJobAsync(host, maxConcurrentOperations: 2);
        var store = host.Services.GetRequiredService<IOperationStore>();
        await EnqueueAsync(store, [.. Enumerable.Range(0, 5).Select(rank => NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.Background, rank))]);

        var claims = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => store.ClaimNextAsync(Start.AddHours(1), 5, Token)));

        claims.SelectMany(Claimed).Count().ShouldBe(2);
    }

    [Fact]
    public async Task claim_for_another_account_while_one_is_at_its_limit()
    {
        await using var host = DatabaseTestHost.Create();
        var busy = await SeedJobAsync(host, maxConcurrentOperations: 1);
        var idle = await SeedJobAsync(host, maxConcurrentOperations: 1);
        var store = host.Services.GetRequiredService<IOperationStore>();
        var busyFirst = NewOperation(busy, new ItemId(Guid.NewGuid()), OperationPriority.Background, 0);
        var busySecond = NewOperation(busy, new ItemId(Guid.NewGuid()), OperationPriority.Background, 1);
        var idleOnly = NewOperation(idle, new ItemId(Guid.NewGuid()), OperationPriority.Background, 2);
        await EnqueueAsync(store, busyFirst, busySecond, idleOnly);

        var claimed = Claimed(await store.ClaimNextAsync(Start.AddHours(1), 5, Token));

        claimed.Select(operation => operation.Id).ShouldBe([busyFirst.Id, idleOnly.Id]);
    }

    [Fact]
    public async Task apply_a_changed_limit_on_the_next_claim()
    {
        await using var host = DatabaseTestHost.Create();
        var job = await SeedJobAsync(host, maxConcurrentOperations: 1);
        var store = host.Services.GetRequiredService<IOperationStore>();
        await EnqueueAsync(store, [.. Enumerable.Range(0, 5).Select(rank => NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.Background, rank))]);
        var before = Claimed(await store.ClaimNextAsync(Start.AddHours(1), 5, Token));
        var accounts = host.Services.GetRequiredService<IAccountStore>();
        var account = Claimed(await accounts.ListAsync(Token)).Single();
        (await accounts.UpdateConcurrencyAsync(account.Id, 4, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();

        var after = Claimed(await store.ClaimNextAsync(Start.AddHours(1), 5, Token));

        before.Count.ShouldBe(1);
        after.Count.ShouldBe(3);
    }

    [Fact]
    public async Task claim_for_the_account_with_the_fewest_running_operations_first()
    {
        await using var host = DatabaseTestHost.Create();
        var crowded = await SeedJobAsync(host);
        var quiet = await SeedJobAsync(host);
        var store = host.Services.GetRequiredService<IOperationStore>();
        var crowdedFirst = NewOperation(crowded, new ItemId(Guid.NewGuid()), OperationPriority.Background, 0);
        var crowdedSecond = NewOperation(crowded, new ItemId(Guid.NewGuid()), OperationPriority.Background, 1);
        var crowdedThird = NewOperation(crowded, new ItemId(Guid.NewGuid()), OperationPriority.UserInitiated, 2);
        var quietOnly = NewOperation(quiet, new ItemId(Guid.NewGuid()), OperationPriority.Background, 3);
        await EnqueueAsync(store, crowdedFirst, crowdedSecond, crowdedThird, quietOnly);

        var claimed = Claimed(await store.ClaimNextAsync(Start.AddHours(1), 4, Token));

        claimed.Select(operation => operation.Id).ShouldBe([crowdedThird.Id, quietOnly.Id, crowdedFirst.Id, crowdedSecond.Id]);
    }

    [Fact]
    public async Task run_one_operation_for_each_account_when_there_is_no_extra_budget()
    {
        var executor = new BlockingOperationExecutor();
        await using var host = SchedulerHost(TimeProvider.System, executor);
        var jobs = new List<SyncJobId>();
        foreach (var _ in Enumerable.Range(0, 10))
            jobs.Add(await SeedJobWithOperationsAsync(host, 4, 3));
        await SetExtraBudgetAsync(host, 0);
        await using var scheduler = host.Services.GetRequiredService<OperationScheduler>();

        scheduler.Start();
        var running = await SettledRunningAsync(host, 10);

        jobs.ShouldAllBe(job => running.GetValueOrDefault(job) == 1);
    }

    [Fact]
    public async Task share_the_extra_budget_across_accounts_in_turn()
    {
        var executor = new BlockingOperationExecutor();
        await using var host = SchedulerHost(TimeProvider.System, executor);
        var first = await SeedJobWithOperationsAsync(host, 8, 6);
        var second = await SeedJobWithOperationsAsync(host, 8, 6);
        await SetExtraBudgetAsync(host, 2);
        await using var scheduler = host.Services.GetRequiredService<OperationScheduler>();

        scheduler.Start();
        var running = await SettledRunningAsync(host, 4);

        running.GetValueOrDefault(first).ShouldBe(2);
        running.GetValueOrDefault(second).ShouldBe(2);
    }

    [Fact]
    public async Task never_run_more_than_an_accounts_limit_whatever_the_extra_budget()
    {
        var executor = new BlockingOperationExecutor();
        await using var host = SchedulerHost(TimeProvider.System, executor);
        var capped = await SeedJobWithOperationsAsync(host, 1, 6);
        var open = await SeedJobWithOperationsAsync(host, 8, 8);
        await SetExtraBudgetAsync(host, 4);
        await using var scheduler = host.Services.GetRequiredService<OperationScheduler>();

        scheduler.Start();
        var running = await SettledRunningAsync(host, 6);

        running.GetValueOrDefault(capped).ShouldBe(1);
        running.GetValueOrDefault(open).ShouldBe(5);
    }

    [Fact]
    public async Task give_an_account_added_while_running_a_worker_without_a_restart()
    {
        var executor = new BlockingOperationExecutor();
        await using var host = SchedulerHost(TimeProvider.System, executor);
        var existing = await SeedJobWithOperationsAsync(host, 4, 3);
        await SetExtraBudgetAsync(host, 0);
        await using var scheduler = host.Services.GetRequiredService<OperationScheduler>();

        scheduler.Start();
        await SettledRunningAsync(host, 1);
        var added = await SeedJobWithOperationsAsync(host, 4, 3);
        var running = await SettledRunningAsync(host, 2);

        running.GetValueOrDefault(existing).ShouldBe(1);
        running.GetValueOrDefault(added).ShouldBe(1);
    }

    [Fact]
    public async Task apply_a_changed_extra_budget_without_a_restart()
    {
        var executor = new BlockingOperationExecutor();
        await using var host = SchedulerHost(TimeProvider.System, executor);
        var job = await SeedJobWithOperationsAsync(host, 8, 10);
        await SetExtraBudgetAsync(host, 0);
        await using var scheduler = host.Services.GetRequiredService<OperationScheduler>();

        scheduler.Start();
        var before = await SettledRunningAsync(host, 1);
        await SetExtraBudgetAsync(host, 2);
        var raised = await SettledRunningAsync(host, 3);
        await SetExtraBudgetAsync(host, 0);
        await Task.Delay(200, Token);
        executor.Release();
        var lowered = await SettledRunningAsync(host, 1);

        before.GetValueOrDefault(job).ShouldBe(1);
        raised.GetValueOrDefault(job).ShouldBe(3);
        lowered.GetValueOrDefault(job).ShouldBe(1);
    }

    [Fact]
    public async Task run_operations_for_different_items_together()
    {
        await using var host = DatabaseTestHost.Create();
        var job = await SeedJobAsync(host);
        var store = host.Services.GetRequiredService<IOperationStore>();
        var first = NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.Background, 0);
        var second = NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.Background, 1);
        await EnqueueAsync(store, first, second);

        var claimed = Claimed(await store.ClaimNextAsync(Start.AddHours(1), 5, Token));

        claimed.Select(operation => operation.Id).ShouldBe([first.Id, second.Id]);
        claimed.ShouldAllBe(operation => operation.Status == OperationStatus.Running && operation.Attempts == 1);
    }

    [Fact]
    public async Task claim_by_priority_then_age()
    {
        await using var host = DatabaseTestHost.Create();
        var job = await SeedJobAsync(host);
        var store = host.Services.GetRequiredService<IOperationStore>();
        var oldBackground = NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.Background, 0);
        var newBackground = NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.Background, 2);
        var maintenance = NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.Maintenance, 1);
        var user = NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.UserInitiated, 3);
        await EnqueueAsync(store, oldBackground, newBackground, maintenance, user);

        var claimed = Claimed(await store.ClaimNextAsync(Start.AddHours(1), 10, Token));
        var listed = Claimed(await store.ListAsync(Token));

        claimed.Select(operation => operation.Id).ShouldBe([user.Id, oldBackground.Id, newBackground.Id, maintenance.Id]);
        listed.Count.ShouldBe(4);
    }

    [Fact]
    public async Task keep_operations_across_a_restart()
    {
        await using var host = DatabaseTestHost.Create();
        var job = await SeedJobAsync(host);
        var store = host.Services.GetRequiredService<IOperationStore>();
        var pending = NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.Background, 0);
        var running = NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.UserInitiated, 1);
        await EnqueueAsync(store, pending, running);
        Claimed(await store.ClaimNextAsync(Start.AddHours(1), 1, Token)).Single().Id.ShouldBe(running.Id);

        await host.RestartAsync();
        await host.Services.GetRequiredService<IDatabaseInitialiser>().InitialiseAsync(Token);
        var listed = Claimed(await host.Services.GetRequiredService<IOperationStore>().ListAsync(Token));

        listed.ShouldBe([running with { Status = OperationStatus.Running, Attempts = 1 }, pending]);
    }

    [Fact]
    public async Task requeue_running_operations_after_a_restart()
    {
        await using var host = DatabaseTestHost.Create();
        var job = await SeedJobAsync(host);
        var store = host.Services.GetRequiredService<IOperationStore>();
        var interrupted = NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.UserInitiated, 0);
        var waiting = NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.Background, 1);
        await EnqueueAsync(store, interrupted, waiting);
        Claimed(await store.ClaimNextAsync(Start.AddHours(1), 1, Token)).Single().Id.ShouldBe(interrupted.Id);

        await host.RestartAsync();
        await host.Services.GetRequiredService<IDatabaseInitialiser>().InitialiseAsync(Token);
        var restarted = host.Services.GetRequiredService<IOperationStore>();
        var requeued = await restarted.RequeueRunningAsync("interrupted by a restart", Token);
        var listed = Claimed(await restarted.ListAsync(Token));
        var claimedAgain = Claimed(await restarted.ClaimNextAsync(Start.AddHours(1), 5, Token));

        requeued.ShouldBeOfType<Ok<int, StoreError>>().Value.ShouldBe(1);
        listed.ShouldBe([interrupted with { Attempts = 1, LastError = "interrupted by a restart" }, waiting]);
        claimedAgain.Select(operation => operation.Id).ShouldBe([interrupted.Id, waiting.Id]);
    }

    [Fact]
    public async Task count_operations_by_status()
    {
        await using var host = DatabaseTestHost.Create();
        var job = await SeedJobAsync(host);
        var store = host.Services.GetRequiredService<IOperationStore>();
        var dead = NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.Background, 0);
        var running = NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.Background, 1);
        var pending = NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.Background, 2);
        await EnqueueAsync(store, dead, running, pending);
        Claimed(await store.ClaimNextAsync(Start.AddHours(1), 2, Token)).Count.ShouldBe(2);
        (await store.FailAsync(dead.Id, "no", null, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();

        var counts = (await store.CountByStatusAsync(Token)).ShouldBeOfType<Ok<IReadOnlyDictionary<OperationStatus, int>, StoreError>>().Value;

        counts[OperationStatus.DeadLetter].ShouldBe(1);
        counts[OperationStatus.Running].ShouldBe(1);
        counts[OperationStatus.Pending].ShouldBe(1);
        counts.GetValueOrDefault(OperationStatus.Completed).ShouldBe(0);
    }

    [Fact]
    public async Task honour_cancellation_when_requeueing_and_counting()
    {
        await using var host = DatabaseTestHost.Create();
        await SeedJobAsync(host);
        var store = host.Services.GetRequiredService<IOperationStore>();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => store.RequeueRunningAsync("x", cancelled.Token));
        await Should.ThrowAsync<OperationCanceledException>(() => store.CountByStatusAsync(cancelled.Token));
    }

    [Fact]
    public async Task retry_a_failed_operation_when_its_next_attempt_is_due_and_dead_letter_it_otherwise()
    {
        await using var host = DatabaseTestHost.Create();
        var job = await SeedJobAsync(host);
        var store = host.Services.GetRequiredService<IOperationStore>();
        var retried = NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.Background, 0);
        var abandoned = NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.Background, 1);
        await EnqueueAsync(store, retried, abandoned);
        Claimed(await store.ClaimNextAsync(Start.AddHours(1), 2, Token)).Count.ShouldBe(2);

        (await store.FailAsync(retried.Id, "timeout", Start.AddHours(2), Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        (await store.FailAsync(abandoned.Id, "access denied", null, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        var tooSoon = Claimed(await store.ClaimNextAsync(Start.AddHours(1), 2, Token));
        var due = Claimed(await store.ClaimNextAsync(Start.AddHours(2), 2, Token));
        var listed = Claimed(await store.ListAsync(Token));

        tooSoon.ShouldBeEmpty();
        due.Select(operation => operation.Id).ShouldBe([retried.Id]);
        due.Single().Attempts.ShouldBe(2);
        var deadLetter = listed.Single(operation => operation.Id == abandoned.Id);
        deadLetter.FinishedUtc.ShouldNotBeNull();
        deadLetter.ShouldBe(abandoned with { Status = OperationStatus.DeadLetter, Attempts = 1, LastError = "access denied", FinishedUtc = deadLetter.FinishedUtc });
    }

    [Fact]
    public async Task refuse_to_finish_an_operation_that_is_not_running()
    {
        await using var host = DatabaseTestHost.Create();
        var job = await SeedJobAsync(host);
        var store = host.Services.GetRequiredService<IOperationStore>();
        var pending = NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.Background, 0);
        await EnqueueAsync(store, pending);

        var completed = await store.CompleteAsync(pending.Id, Token);
        var failed = await store.FailAsync(new OperationId(Guid.NewGuid()), "x", null, Token);

        completed.ShouldBeOfType<Fail<Unit, StoreError>>().Error.Value.ShouldBe(new OperationNotRunning(pending.Id));
        failed.ShouldBeOfType<Fail<Unit, StoreError>>().Error.Value.ShouldBeOfType<OperationNotRunning>();
    }

    [Fact]
    public async Task refuse_an_operation_for_an_unknown_job()
    {
        await using var host = DatabaseTestHost.Create();
        await host.Services.GetRequiredService<IDatabaseInitialiser>().InitialiseAsync(Token);
        var store = host.Services.GetRequiredService<IOperationStore>();
        var orphan = NewOperation(new SyncJobId(Guid.NewGuid()), new ItemId(Guid.NewGuid()), OperationPriority.Background, 0);

        var result = await store.EnqueueAsync(orphan, Token);

        result.ShouldBeOfType<Fail<Unit, StoreError>>().Error.Value.ShouldBeOfType<SyncJobNotFound>();
    }

    [Fact]
    public async Task honour_cancellation()
    {
        await using var host = DatabaseTestHost.Create();
        var job = await SeedJobAsync(host);
        var store = host.Services.GetRequiredService<IOperationStore>();
        var operation = NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.Background, 0);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => store.EnqueueAsync(operation, cancelled.Token));
        await Should.ThrowAsync<OperationCanceledException>(() => store.ClaimNextAsync(Start, 1, cancelled.Token));
        await Should.ThrowAsync<OperationCanceledException>(() => store.CompleteAsync(operation.Id, cancelled.Token));
        await Should.ThrowAsync<OperationCanceledException>(() => store.FailAsync(operation.Id, "x", null, cancelled.Token));
        await Should.ThrowAsync<OperationCanceledException>(() => store.ListAsync(cancelled.Token));
        Claimed(await store.ListAsync(Token)).ShouldBeEmpty();
    }

    [Fact]
    public async Task dead_letter_one_file_and_keep_processing_the_rest()
    {
        var time = new ManualTimeProvider(Start);
        var poisoned = new ItemId(Guid.NewGuid());
        var executor = new ScriptedOperationExecutor(operation => operation.ItemId == poisoned ? new Fail<Unit, ProviderError>(new Permanent("forbidden")) : new Ok<Unit, ProviderError>(Unit.Instance));
        await using var host = SchedulerHost(time, executor);
        var job = await SeedJobAsync(host);
        var store = host.Services.GetRequiredService<IOperationStore>();
        var bad = NewOperation(job, poisoned, OperationPriority.UserInitiated, 0);
        var good = NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.Background, 1);
        var later = NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.Background, 2);
        await EnqueueAsync(store, bad, good, later);
        var scheduler = host.Services.GetRequiredService<OperationScheduler>();

        await DrainAsync(scheduler);
        var listed = Claimed(await store.ListAsync(Token));

        listed.Single(operation => operation.Id == bad.Id).Status.ShouldBe(OperationStatus.DeadLetter);
        listed.Single(operation => operation.Id == bad.Id).Attempts.ShouldBe(1);
        listed.Single(operation => operation.Id == bad.Id).LastError.ShouldNotBeNull().ShouldContain("forbidden");
        listed.Single(operation => operation.Id == good.Id).Status.ShouldBe(OperationStatus.Completed);
        listed.Single(operation => operation.Id == later.Id).Status.ShouldBe(OperationStatus.Completed);
    }

    [Fact]
    public async Task retry_with_back_off_before_dead_lettering()
    {
        var time = new ManualTimeProvider(Start);
        var executor = new ScriptedOperationExecutor(_ => new Fail<Unit, ProviderError>(new Transient("network drop")));
        await using var host = SchedulerHost(time, executor);
        var job = await SeedJobAsync(host);
        var store = host.Services.GetRequiredService<IOperationStore>();
        var operation = NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.Background, 0);
        await EnqueueAsync(store, operation);
        var scheduler = host.Services.GetRequiredService<OperationScheduler>();

        await RunOnceAsync(scheduler, expectProcessed: true);
        var afterFirst = await OnlyAsync(store);
        await RunOnceAsync(scheduler, expectProcessed: false);
        time.Advance(TimeSpan.FromSeconds(10));
        await RunOnceAsync(scheduler, expectProcessed: true);
        var afterSecond = await OnlyAsync(store);
        time.Advance(TimeSpan.FromSeconds(19));
        await RunOnceAsync(scheduler, expectProcessed: false);
        time.Advance(TimeSpan.FromSeconds(1));
        await RunOnceAsync(scheduler, expectProcessed: true);
        var afterThird = await OnlyAsync(store);

        afterFirst.Status.ShouldBe(OperationStatus.Pending);
        afterFirst.Attempts.ShouldBe(1);
        afterFirst.NextAttemptUtc.ShouldBe(Start.AddSeconds(10));
        afterFirst.LastError.ShouldNotBeNull().ShouldContain("network drop");
        afterSecond.Attempts.ShouldBe(2);
        afterSecond.NextAttemptUtc.ShouldBe(Start.AddSeconds(30));
        afterThird.Status.ShouldBe(OperationStatus.DeadLetter);
        afterThird.Attempts.ShouldBe(3);
        await RunOnceAsync(scheduler, expectProcessed: false);
        executor.Executed.Count.ShouldBe(3);
    }

    [Fact]
    public async Task wait_the_provider_requested_time_when_rate_limited()
    {
        var time = new ManualTimeProvider(Start);
        var executor = new ScriptedOperationExecutor(_ => new Fail<Unit, ProviderError>(new RateLimited(TimeSpan.FromMinutes(7))));
        await using var host = SchedulerHost(time, executor);
        var job = await SeedJobAsync(host);
        var store = host.Services.GetRequiredService<IOperationStore>();
        await EnqueueAsync(store, NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.Background, 0));

        await RunOnceAsync(host.Services.GetRequiredService<OperationScheduler>(), expectProcessed: true);

        (await OnlyAsync(store)).NextAttemptUtc.ShouldBe(Start.AddMinutes(7));
    }

    [Fact]
    public async Task hold_back_every_pending_operation_of_the_account_when_rate_limited()
    {
        var time = new ManualTimeProvider(Start);
        var throttled = new ItemId(Guid.NewGuid());
        var executor = new ScriptedOperationExecutor(operation => operation.ItemId == throttled ? new Fail<Unit, ProviderError>(new RateLimited(TimeSpan.FromMinutes(7))) : new Ok<Unit, ProviderError>(Unit.Instance));
        await using var host = SchedulerHost(time, executor);
        var job = await SeedJobAsync(host);
        var otherAccount = await SeedJobAsync(host);
        var store = host.Services.GetRequiredService<IOperationStore>();
        var sibling = NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.Background, 1);
        var unrelated = NewOperation(otherAccount, new ItemId(Guid.NewGuid()), OperationPriority.Background, 2);
        await EnqueueAsync(store, NewOperation(job, throttled, OperationPriority.UserInitiated, 0), sibling, unrelated);
        var scheduler = host.Services.GetRequiredService<OperationScheduler>();

        await DrainAsync(scheduler);
        var listed = Claimed(await store.ListAsync(Token));

        listed.Single(operation => operation.Id == sibling.Id).Status.ShouldBe(OperationStatus.Pending);
        listed.Single(operation => operation.Id == sibling.Id).NextAttemptUtc.ShouldBe(Start.AddMinutes(7));
        listed.Single(operation => operation.Id == unrelated.Id).Status.ShouldBe(OperationStatus.Completed);
        executor.Executed.Count.ShouldBe(2);
    }

    [Fact]
    public async Task keep_retrying_without_using_up_attempts_when_rate_limited()
    {
        var time = new ManualTimeProvider(Start);
        var executor = new ScriptedOperationExecutor(_ => new Fail<Unit, ProviderError>(new RateLimited(TimeSpan.FromSeconds(30))));
        await using var host = SchedulerHost(time, executor);
        var job = await SeedJobAsync(host);
        var store = host.Services.GetRequiredService<IOperationStore>();
        await EnqueueAsync(store, NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.Background, 0));
        var scheduler = host.Services.GetRequiredService<OperationScheduler>();

        foreach (var _ in Enumerable.Range(0, 5))
        {
            await RunOnceAsync(scheduler, expectProcessed: true);
            time.Advance(TimeSpan.FromSeconds(30));
        }

        var operation = await OnlyAsync(store);
        operation.Status.ShouldBe(OperationStatus.Pending);
        operation.Attempts.ShouldBe(0);
        operation.LastError.ShouldNotBeNull().ShouldContain("RateLimited");
        executor.Executed.Count.ShouldBe(5);
    }

    [Fact]
    public async Task honour_cancellation_in_the_scheduler()
    {
        var executor = new ScriptedOperationExecutor(_ => new Ok<Unit, ProviderError>(Unit.Instance));
        await using var host = SchedulerHost(new ManualTimeProvider(Start), executor);
        var job = await SeedJobAsync(host);
        var store = host.Services.GetRequiredService<IOperationStore>();
        await EnqueueAsync(store, NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.Background, 0));
        var scheduler = host.Services.GetRequiredService<OperationScheduler>();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => scheduler.RunOnceAsync(cancelled.Token));

        (await OnlyAsync(store)).Status.ShouldBe(OperationStatus.Pending);
        executor.Executed.ShouldBeEmpty();
    }

    [Fact]
    public async Task stop_cleanly_after_working_through_the_queue()
    {
        var executor = new ScriptedOperationExecutor(_ => new Ok<Unit, ProviderError>(Unit.Instance));
        await using var host = SchedulerHost(TimeProvider.System, executor);
        var job = await SeedJobAsync(host);
        var store = host.Services.GetRequiredService<IOperationStore>();
        await EnqueueAsync(store, NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.Background, 0), NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.Background, 1));
        await using var scheduler = host.Services.GetRequiredService<OperationScheduler>();

        scheduler.Start();
        scheduler.Start();
        await WaitUntilAllCompletedAsync(store);
        await scheduler.StopAsync(Token);
        await scheduler.StopAsync(Token);

        Claimed(await store.ListAsync(Token)).ShouldAllBe(operation => operation.Status == OperationStatus.Completed);
    }

    [Fact]
    public async Task skip_the_claimed_operations_of_a_held_job()
    {
        var executor = new ScriptedOperationExecutor(_ => new Ok<Unit, ProviderError>(Unit.Instance));
        await using var host = SchedulerHost(new ManualTimeProvider(Start), executor);
        var job = await SeedJobAsync(host);
        var store = host.Services.GetRequiredService<IOperationStore>();
        await EnqueueAsync(store, NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.Background, 0));
        var scheduler = host.Services.GetRequiredService<OperationScheduler>();

        await scheduler.HoldAsync(job, Token);
        await RunOnceAsync(scheduler, expectProcessed: true);

        executor.Executed.ShouldBeEmpty();
    }

    [Fact]
    public async Task run_the_operations_of_a_job_again_once_released()
    {
        var executor = new ScriptedOperationExecutor(_ => new Ok<Unit, ProviderError>(Unit.Instance));
        await using var host = SchedulerHost(new ManualTimeProvider(Start), executor);
        var job = await SeedJobAsync(host);
        var store = host.Services.GetRequiredService<IOperationStore>();
        await EnqueueAsync(store, NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.Background, 0));
        var scheduler = host.Services.GetRequiredService<OperationScheduler>();

        await scheduler.HoldAsync(job, Token);
        scheduler.Release(job);
        await RunOnceAsync(scheduler, expectProcessed: true);

        executor.Executed.Count.ShouldBe(1);
    }

    [Fact]
    public async Task wait_for_a_running_operation_of_the_job_before_holding_it()
    {
        using var gate = new ManualResetEventSlim();
        var executor = new ScriptedOperationExecutor(_ =>
        {
            gate.Wait(Token);

            return new Ok<Unit, ProviderError>(Unit.Instance);
        });
        await using var host = SchedulerHost(new ManualTimeProvider(Start), executor);
        var job = await SeedJobAsync(host);
        var store = host.Services.GetRequiredService<IOperationStore>();
        await EnqueueAsync(store, NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.Background, 0));
        var scheduler = host.Services.GetRequiredService<OperationScheduler>();
        var running = Task.Run(() => scheduler.RunOnceAsync(Token), Token);
        while (executor.Executed.Count == 0) await Task.Delay(10, Token);

        var held = scheduler.HoldAsync(job, Token);
        await Task.Delay(100, Token);
        var heldWhileRunning = held.IsCompleted;
        gate.Set();
        await held.WaitAsync(TimeSpan.FromSeconds(10), Token);
        await running;

        heldWhileRunning.ShouldBeFalse();
        (await OnlyAsync(store)).Status.ShouldBe(OperationStatus.Completed);
    }

    [Fact]
    public async Task honour_cancellation_while_holding_a_job()
    {
        using var gate = new ManualResetEventSlim();
        var executor = new ScriptedOperationExecutor(_ =>
        {
            gate.Wait(Token);

            return new Ok<Unit, ProviderError>(Unit.Instance);
        });
        await using var host = SchedulerHost(new ManualTimeProvider(Start), executor);
        var job = await SeedJobAsync(host);
        await EnqueueAsync(host.Services.GetRequiredService<IOperationStore>(), NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.Background, 0));
        var scheduler = host.Services.GetRequiredService<OperationScheduler>();
        var running = Task.Run(() => scheduler.RunOnceAsync(Token), Token);
        while (executor.Executed.Count == 0) await Task.Delay(10, Token);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => scheduler.HoldAsync(job, cancelled.Token));

        gate.Set();
        await running;
    }

    private static DatabaseTestHost SchedulerHost(TimeProvider time, IOperationExecutor executor)
        => DatabaseTestHost.Create(services =>
        {
            services.AddSingleton(time);
            services.AddSingleton(executor);
            services.AddSyncEngine();
            services.Configure<OperationSchedulerOptions>(options =>
            {
                options.MaxAttempts = 3;
                options.RetryBaseDelay = TimeSpan.FromSeconds(10);
                options.PollInterval = TimeSpan.FromMilliseconds(10);
            });
        });

    private static async Task<SyncJobId> SeedJobWithOperationsAsync(DatabaseTestHost host, int maxConcurrentOperations, int operations)
    {
        var job = await SeedJobAsync(host, maxConcurrentOperations);
        await EnqueueAsync(host.Services.GetRequiredService<IOperationStore>(), [.. Enumerable.Range(0, operations).Select(rank => NewOperation(job, new ItemId(Guid.NewGuid()), OperationPriority.Background, rank))]);

        return job;
    }

    private static async Task SetExtraBudgetAsync(DatabaseTestHost host, int extra)
        => (await host.Services.GetRequiredService<ISettingsStore>().SetAsync(SettingNames.ExtraParallelOperations, extra.ToString(System.Globalization.CultureInfo.InvariantCulture), Token)).ShouldBeOfType<Ok<Unit, StoreError>>();

    private static async Task<IReadOnlyDictionary<SyncJobId, int>> SettledRunningAsync(DatabaseTestHost host, int total)
    {
        var store = host.Services.GetRequiredService<IOperationStore>();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        while (true)
        {
            while ((await RunningByJobAsync(store, timeout.Token)).Values.Sum() != total) await Task.Delay(10, timeout.Token);
            await Task.Delay(200, timeout.Token);

            // Finishing operations can pass through the total on the way to it, so only a total that holds after the pause counts as settled.
            var settled = await RunningByJobAsync(store, timeout.Token);
            if (settled.Values.Sum() == total) return settled;
        }
    }

    private static async Task<IReadOnlyDictionary<SyncJobId, int>> RunningByJobAsync(IOperationStore store, CancellationToken cancellationToken)
    {
        var counts = (await store.CountByJobAndStatusAsync(cancellationToken)).ShouldBeOfType<Ok<IReadOnlyDictionary<SyncJobId, IReadOnlyDictionary<OperationStatus, int>>, StoreError>>().Value;

        return counts.ToDictionary(pair => pair.Key, pair => pair.Value.GetValueOrDefault(OperationStatus.Running));
    }

    private static async Task RunOnceAsync(OperationScheduler scheduler, bool expectProcessed)
        => (await scheduler.RunOnceAsync(Token)).ShouldBeOfType<Ok<bool, StoreError>>().Value.ShouldBe(expectProcessed);

    private static async Task WaitUntilAllCompletedAsync(IOperationStore store)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        while (Claimed(await store.ListAsync(timeout.Token)).Any(operation => operation.Status != OperationStatus.Completed)) await Task.Delay(10, timeout.Token);
    }

    private static async Task DrainAsync(OperationScheduler scheduler)
    {
        while ((await scheduler.RunOnceAsync(Token)).ShouldBeOfType<Ok<bool, StoreError>>().Value) { }
    }

    private static async Task<Operation> OnlyAsync(IOperationStore store) => Claimed(await store.ListAsync(Token)).Single();

    private static Operation NewOperation(SyncJobId job, ItemId item, OperationPriority priority, int ageRank)
        => new(new OperationId(Guid.NewGuid()), job, item, OperationType.UploadFile, priority, OperationStatus.Pending, 0, Start, null, Start.AddMinutes(ageRank));

    private static IReadOnlyList<Operation> Claimed(Result<IReadOnlyList<Operation>, StoreError> result)
        => result.ShouldBeOfType<Ok<IReadOnlyList<Operation>, StoreError>>().Value;

    private static IReadOnlyList<Account> Claimed(Result<IReadOnlyList<Account>, StoreError> result)
        => result.ShouldBeOfType<Ok<IReadOnlyList<Account>, StoreError>>().Value;

    private static async Task EnqueueAsync(IOperationStore store, params Operation[] operations)
    {
        foreach (var operation in operations) (await store.EnqueueAsync(operation, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
    }

    private static async Task<SyncJobId> SeedJobAsync(DatabaseTestHost host, int maxConcurrentOperations = 4)
    {
        var identifier = $"acct-{Guid.NewGuid():N}";
        var account = new Account(new AccountId(Guid.NewGuid()), "OneDrive", "ada@example.com", identifier, Start, MaxConcurrentOperations: maxConcurrentOperations);
        var job = new SyncJob(new SyncJobId(Guid.NewGuid()), account.Id, "OneDrive", "/home/ada/OneDrive", new RemoteItemId("root"), BootstrapMode.Download, true, Start, Start);
        await host.Services.GetRequiredService<IDatabaseInitialiser>().InitialiseAsync(Token);
        (await host.Services.GetRequiredService<IAccountStore>().AddAsync(account, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        (await host.Services.GetRequiredService<ISyncJobStore>().AddAsync(job, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();

        return job.Id;
    }
}
