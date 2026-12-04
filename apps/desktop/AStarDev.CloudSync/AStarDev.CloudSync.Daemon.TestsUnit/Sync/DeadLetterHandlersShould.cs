using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Daemon.TestsUnit.Sync;

public sealed class DeadLetterHandlersShould
{
    private static readonly DateTimeOffset Start = new(2026, 11, 22, 0, 0, 0, TimeSpan.Zero);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task list_one_page_of_the_dead_letters_with_how_many_there_are()
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        var first = await SeedDeadLetterAsync(host);
        var store = host.Services.GetRequiredService<IOperationStore>();
        var others = new[] { await SeedPendingAsync(host, first.SyncJobId), await SeedPendingAsync(host, first.SyncJobId) };
        (await store.ClaimNextAsync(Start.AddHours(1), 2, Token)).ShouldBeOfType<Ok<IReadOnlyList<Operation>, StoreError>>().Value.Count.ShouldBe(2);
        foreach (var other in others)
            (await store.FailAsync(other.Id, "access denied", null, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        var query = host.Services.GetRequiredService<DeadLettersQuery>();

        var pages = new List<DeadLettersView>();
        foreach (var skip in new[] { 0, 1, 2 })
            pages.Add((await query.HandleAsync(new GetDeadLetters(skip, 1), Token)).ShouldBeOfType<Ok<DeadLettersView, IpcError>>().Value);

        pages.Select(page => (page.Total, page.DeadLetters.Count)).ShouldBe([(3, 1), (3, 1), (3, 1)]);
        pages.Select(page => page.DeadLetters[0].OperationId).ShouldBe([first.Id.Value, .. others.Select(other => other.Id.Value)], ignoreOrder: true);
    }

    [Fact]
    public async Task list_the_dead_lettered_operations_only()
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        var dead = await SeedDeadLetterAsync(host);
        await SeedPendingAsync(host, dead.SyncJobId);

        var result = await host.Services.GetRequiredService<DeadLettersQuery>().HandleAsync(new GetDeadLetters(), Token);

        var view = result.ShouldBeOfType<Ok<DeadLettersView, IpcError>>().Value.DeadLetters.ShouldHaveSingleItem();
        view.OperationId.ShouldBe(dead.Id.Value);
        view.ItemId.ShouldBe(dead.ItemId.Value);
        view.Type.ShouldBe(nameof(OperationType.UploadFile));
        view.Attempts.ShouldBe(1);
        view.LastError.ShouldBe("access denied");
        view.CreatedUtc.ShouldBe(Start);
    }

    [Fact]
    public async Task name_the_path_of_each_item()
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        var account = await host.AddAccountAsync("ada", AccountStatus.Connected, Token);
        var job = await host.AddJobAsync(account, "/home/ada/OneDrive", Token);
        await host.Services.GetRequiredService<ILocalObservationStore>().RecordAsync(job.Id, [new LocalSnapshot(new RelativePath("Reports/a.txt"), 42, Start, null, null)], [], Start, Token);
        var item = (await host.Services.GetRequiredService<IItemStateStore>().ListAsync(job.Id, Token)).ShouldBeOfType<Ok<IReadOnlyList<StoredItem>, StoreError>>().Value.ShouldHaveSingleItem();
        await DeadLetterAsync(host, await SeedPendingAsync(host, job.Id, item.ItemId));

        var result = await host.Services.GetRequiredService<DeadLettersQuery>().HandleAsync(new GetDeadLetters(), Token);

        result.ShouldBeOfType<Ok<DeadLettersView, IpcError>>().Value.DeadLetters.ShouldHaveSingleItem().Path.ShouldBe("Reports/a.txt");
    }

    [Fact]
    public async Task leave_the_path_empty_when_the_item_is_unknown()
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        await SeedDeadLetterAsync(host);

        var result = await host.Services.GetRequiredService<DeadLettersQuery>().HandleAsync(new GetDeadLetters(), Token);

        result.ShouldBeOfType<Ok<DeadLettersView, IpcError>>().Value.DeadLetters.ShouldHaveSingleItem().Path.ShouldBeEmpty();
    }

    [Fact]
    public async Task name_the_account_of_each_dead_letter()
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        var first = await SeedDeadLetterAsync(host);
        var other = await host.AddAccountAsync("grace", AccountStatus.Connected, Token);
        var job = await host.AddJobAsync(other, "/home/grace/OneDrive", Token);
        var second = await DeadLetterAsync(host, await SeedPendingAsync(host, job.Id));

        var result = await host.Services.GetRequiredService<DeadLettersQuery>().HandleAsync(new GetDeadLetters(), Token);

        result.ShouldBeOfType<Ok<DeadLettersView, IpcError>>().Value.DeadLetters.Select(view => (view.OperationId, view.AccountName))
            .ShouldBe([(first.Id.Value, "ada@example.com"), (second.Id.Value, "grace@example.com")], ignoreOrder: true);
    }

    [Theory]
    [InlineData(DeadLetterResolution.Retry)]
    [InlineData(DeadLetterResolution.Ignore)]
    public async Task list_and_resolve_a_dead_letter_of_an_unknown_account(DeadLetterResolution resolution)
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        var dead = await SeedDeadLetterAsync(host);
        // The database ties every operation to a job and every job to an account, so only the account list can miss one, as when a disconnect lands mid-query.
        var query = new DeadLettersQuery(host.Services.GetRequiredService<IOperationStore>(), new OperationLookup(host.Services.GetRequiredService<ISyncJobStore>(), new NoAccounts(), host.Services.GetRequiredService<CanonicalStateReader>()));

        var listed = await query.HandleAsync(new GetDeadLetters(), Token);
        var resolved = resolution == DeadLetterResolution.Retry
            ? await host.Services.GetRequiredService<RetryOperationHandler>().HandleAsync(new RetryOperation(dead.Id.Value), Token)
            : await host.Services.GetRequiredService<IgnoreOperationHandler>().HandleAsync(new IgnoreOperation(dead.Id.Value), Token);

        listed.ShouldBeOfType<Ok<DeadLettersView, IpcError>>().Value.DeadLetters.ShouldHaveSingleItem().AccountName.ShouldBeEmpty();
        resolved.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.Accepted);
    }

    [Fact]
    public async Task requeue_on_retry()
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        var dead = await SeedDeadLetterAsync(host);

        var result = await host.Services.GetRequiredService<RetryOperationHandler>().HandleAsync(new RetryOperation(dead.Id.Value), Token);

        result.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.Accepted);
        var stored = await StoredAsync(host, dead.Id);
        stored.Status.ShouldBe(OperationStatus.Pending);
        stored.Attempts.ShouldBe(0);
    }

    [Fact]
    public async Task drop_on_ignore()
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        var dead = await SeedDeadLetterAsync(host);

        var result = await host.Services.GetRequiredService<IgnoreOperationHandler>().HandleAsync(new IgnoreOperation(dead.Id.Value), Token);

        result.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.Accepted);
        (await host.Services.GetRequiredService<IOperationStore>().ListAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<Operation>, StoreError>>().Value.ShouldBeEmpty();
    }

    [Fact]
    public async Task reject_an_operation_that_is_not_dead_lettered()
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        var dead = await SeedDeadLetterAsync(host);
        var pending = await SeedPendingAsync(host, dead.SyncJobId);

        var retry = await host.Services.GetRequiredService<RetryOperationHandler>().HandleAsync(new RetryOperation(pending.Id.Value), Token);
        var ignore = await host.Services.GetRequiredService<IgnoreOperationHandler>().HandleAsync(new IgnoreOperation(Guid.NewGuid()), Token);

        retry.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.Rejected);
        ignore.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.Rejected);
    }

    [Theory]
    [InlineData(DeadLetterResolution.Retry)]
    [InlineData(DeadLetterResolution.Ignore)]
    public async Task resolve_all_the_dead_letters(DeadLetterResolution resolution)
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        var dead = await SeedDeadLetterAsync(host);

        var result = await host.Services.GetRequiredService<ResolveAllDeadLettersHandler>().HandleAsync(new ResolveAllDeadLetters(resolution, 1), Token);

        result.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.Accepted);
        var left = (await host.Services.GetRequiredService<IOperationStore>().ListAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<Operation>, StoreError>>().Value;
        left.Select(operation => (operation.Id, operation.Status)).ShouldBe(resolution == DeadLetterResolution.Retry ? [(dead.Id, OperationStatus.Pending)] : []);
    }

    [Fact]
    public async Task refuse_to_resolve_all_when_the_count_differs()
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        var dead = await SeedDeadLetterAsync(host);

        var result = await host.Services.GetRequiredService<ResolveAllDeadLettersHandler>().HandleAsync(new ResolveAllDeadLetters(DeadLetterResolution.Ignore, 2), Token);

        var reply = result.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value;
        reply.Outcome.ShouldBe(CommandOutcome.Rejected);
        reply.Message.ShouldNotBeNullOrWhiteSpace();
        (await StoredAsync(host, dead.Id)).Status.ShouldBe(OperationStatus.DeadLetter);
    }

    [Fact]
    public async Task refuse_an_unknown_resolution()
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        var dead = await SeedDeadLetterAsync(host);

        var result = await host.Services.GetRequiredService<ResolveAllDeadLettersHandler>().HandleAsync(new ResolveAllDeadLetters((DeadLetterResolution)99, 1), Token);

        result.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.ValidationError);
        (await StoredAsync(host, dead.Id)).Status.ShouldBe(OperationStatus.DeadLetter);
    }

    [Fact]
    public async Task honour_cancellation()
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        await host.InitialiseDatabaseAsync(Token);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => host.Services.GetRequiredService<DeadLettersQuery>().HandleAsync(new GetDeadLetters(), cancelled.Token));
        await Should.ThrowAsync<OperationCanceledException>(() => host.Services.GetRequiredService<RetryOperationHandler>().HandleAsync(new RetryOperation(Guid.NewGuid()), cancelled.Token));
        await Should.ThrowAsync<OperationCanceledException>(() => host.Services.GetRequiredService<IgnoreOperationHandler>().HandleAsync(new IgnoreOperation(Guid.NewGuid()), cancelled.Token));
        await Should.ThrowAsync<OperationCanceledException>(() => host.Services.GetRequiredService<ResolveAllDeadLettersHandler>().HandleAsync(new ResolveAllDeadLetters(DeadLetterResolution.Retry, 1), cancelled.Token));
    }

    private static async Task<Operation> SeedDeadLetterAsync(DaemonTestHost host)
    {
        var account = await host.AddAccountAsync("ada", AccountStatus.Connected, Token);
        var job = await host.AddJobAsync(account, "/home/ada/OneDrive", Token);

        return await DeadLetterAsync(host, await SeedPendingAsync(host, job.Id));
    }

    private static async Task<Operation> DeadLetterAsync(DaemonTestHost host, Operation operation)
    {
        var store = host.Services.GetRequiredService<IOperationStore>();
        (await store.ClaimNextAsync(Start.AddHours(1), 1, Token)).ShouldBeOfType<Ok<IReadOnlyList<Operation>, StoreError>>().Value.ShouldHaveSingleItem();
        (await store.FailAsync(operation.Id, "access denied", null, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();

        return operation;
    }

    private static async Task<Operation> SeedPendingAsync(DaemonTestHost host, SyncJobId job, ItemId? item = null)
    {
        var operation = new Operation(new OperationId(Guid.NewGuid()), job, item ?? new ItemId(Guid.NewGuid()), OperationType.UploadFile, OperationPriority.Background, OperationStatus.Pending, 0, Start, null, Start);
        (await host.Services.GetRequiredService<IOperationStore>().EnqueueAsync(operation, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();

        return operation;
    }

    private static async Task<Operation> StoredAsync(DaemonTestHost host, OperationId id)
        => (await host.Services.GetRequiredService<IOperationStore>().ListAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<Operation>, StoreError>>().Value.Single(operation => operation.Id == id);

    private sealed class NoAccounts : IAccountStore
    {
        public Task<Result<IReadOnlyList<Account>, StoreError>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<Result<IReadOnlyList<Account>, StoreError>>(new Ok<IReadOnlyList<Account>, StoreError>([]));

        public Task<Result<Unit, StoreError>> AddAsync(Account account, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Account, StoreError>> GetAsync(AccountId id, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Unit, StoreError>> UpdateStatusAsync(AccountId id, AccountStatus status, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Unit, StoreError>> UpdateConcurrencyAsync(AccountId id, int maxConcurrentOperations, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Unit, StoreError>> RemoveAsync(AccountId id, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
