using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Operations;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.UI.Queue;
using AStarDev.CloudSync.UI.TestsUnit.TestSupport;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.UI.TestsUnit.Queue;

public sealed class QueueViewModelShould
{
    private static readonly DateTimeOffset Created = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static DeadLetterView DeadLetter(string error) => new(Guid.NewGuid(), Guid.NewGuid(), "Docs/a.txt", "UploadFile", 5, error, Created, "Ada");

    private static Result<DeadLettersView, IpcError> Reply(params DeadLetterView[] views) => new Ok<DeadLettersView, IpcError>(new DeadLettersView(views.Length, views));

    [Fact]
    public void show_a_real_count_per_status_and_the_pending_and_running_operations()
    {
        using var host = OperationScreensHost.Create();
        var queue = host.Screen<QueueViewModel>();
        var running = new QueuedOperationView(Guid.NewGuid(), "OneDrive", "UploadFile", "Running", "a.txt", 1, Created);

        host.Services.GetRequiredService<ConnectionViewModel>().Queue = new QueueView(2, 1, 4, 0, [running], []);

        queue.StatusCounts.Select(count => count.Text).ShouldBe(["Pending: 2", "Running: 1", "Completed: 4"]);
        queue.Rows.ShouldHaveSingleItem().Entry.Status.ShouldBe(OperationStatus.Running);
    }

    [Fact]
    public void show_running_operations_above_pending_ones_each_newest_queued_first()
    {
        using var host = OperationScreensHost.Create();
        var queue = host.Screen<QueueViewModel>();
        var running = new QueuedOperationView(Guid.NewGuid(), "OneDrive", "UploadFile", "Running", "running.txt", 1, Created);
        var olderPending = new QueuedOperationView(Guid.NewGuid(), "OneDrive", "UploadFile", "Pending", "older.txt", 1, Created.AddMinutes(1));
        var newerPending = new QueuedOperationView(Guid.NewGuid(), "OneDrive", "UploadFile", "Pending", "newer.txt", 1, Created.AddMinutes(2));

        host.Services.GetRequiredService<ConnectionViewModel>().Queue = new QueueView(2, 1, 0, 0, [newerPending, running, olderPending], []);

        queue.Rows.Select(row => row.Entry.Path).ShouldBe(["running.txt", "newer.txt", "older.txt"]);
    }

    [Fact]
    public void keep_running_operations_on_top_when_filtered_by_provider_or_type()
    {
        using var host = OperationScreensHost.Create();
        var queue = host.Screen<QueueViewModel>();
        var running = new QueuedOperationView(Guid.NewGuid(), "OneDrive", "UploadFile", "Running", "running.txt", 1, Created);
        var pending = new QueuedOperationView(Guid.NewGuid(), "OneDrive", "UploadFile", "Pending", "pending.txt", 1, Created.AddMinutes(1));
        var other = new QueuedOperationView(Guid.NewGuid(), "Fake", "DownloadFile", "Pending", "other.txt", 1, Created.AddMinutes(2));
        host.Services.GetRequiredService<ConnectionViewModel>().Queue = new QueueView(2, 1, 0, 0, [pending, other, running], []);

        queue.SelectedProvider = queue.ProviderChoices.Single(choice => choice.Value == "OneDrive");
        var byProvider = queue.Rows.Select(row => row.Entry.Path).ToList();
        queue.SelectedProvider = queue.ProviderChoices[0];
        queue.SelectedType = queue.TypeChoices.Single(choice => choice.Value == nameof(OperationType.Upload));

        byProvider.ShouldBe(["running.txt", "pending.txt"]);
        queue.Rows.Select(row => row.Entry.Path).ShouldBe(["running.txt", "pending.txt"]);
    }

    [Fact]
    public void follow_the_queue_when_it_changes()
    {
        using var host = OperationScreensHost.Create();
        var queue = host.Screen<QueueViewModel>();
        var connection = host.Services.GetRequiredService<ConnectionViewModel>();
        connection.Queue = new QueueView(1, 0, 0, 0, [new QueuedOperationView(Guid.NewGuid(), "OneDrive", "UploadFile", "Pending", "a.txt", 1, Created)], []);

        connection.Queue = new QueueView(0, 0, 1, 1, [], []);

        queue.StatusCounts.Select(count => count.Text).ShouldBe(["Completed: 1", "Failed: 1"]);
        queue.Rows.ShouldBeEmpty();
    }

    [Fact]
    public void show_each_accounts_running_count_against_its_limit_beside_the_total_and_follow_changes()
    {
        using var host = OperationScreensHost.Create();
        var queue = host.Screen<QueueViewModel>();
        var connection = host.Services.GetRequiredService<ConnectionViewModel>();
        var work = Guid.NewGuid();
        var home = Guid.NewGuid();
        connection.Queue = new QueueView(0, 3, 0, 0, [], [new AccountRunningView(work, "work@example.com", 2, 2), new AccountRunningView(home, "home@example.com", 1, 4)]);

        connection.Queue = new QueueView(0, 1, 2, 0, [], [new AccountRunningView(work, "work@example.com", 0, 2), new AccountRunningView(home, "home@example.com", 1, 4)]);

        queue.StatusCounts.Select(count => count.Text).ShouldBe(["Running: 1", "Completed: 2"]);
        queue.AccountsRunning.ShouldBe(["work@example.com: 0 / 2 running", "home@example.com: 1 / 4 running"]);
    }

    [Fact]
    public void show_no_count_before_the_daemon_has_reported()
    {
        using var host = OperationScreensHost.Create();

        host.Screen<QueueViewModel>().StatusCounts.ShouldBeEmpty();
        host.Screen<QueueViewModel>().AccountsRunning.ShouldBeEmpty();
    }

    [Fact]
    public void hide_the_filters_and_point_conflicts_to_their_own_screen()
    {
        using var host = OperationScreensHost.Create();

        var queue = host.Screen<QueueViewModel>();

        queue.ShowTools.ShouldBeFalse();
        queue.ConflictsNote.ShouldNotStartWith("!");
    }

    [Fact]
    public async Task list_dead_letters_with_retry_and_ignore()
    {
        var first = DeadLetter("access denied");
        var second = DeadLetter("corrupt file");
        var client = new FakeIpcClient([], available: true) { DeadLettersReply = Reply(second) };
        using var host = OperationScreensHost.Create(client);
        var queue = host.Screen<QueueViewModel>();
        var connection = host.Services.GetRequiredService<ConnectionViewModel>();

        connection.DeadLetters.Add(first);
        connection.DeadLetters.Add(second);
        var row = queue.DeadLetters.First();
        row.TypeText.ShouldBe("Upload file");
        row.AttemptsText.ShouldBe("Attempts: 5");
        row.ErrorText.ShouldBe("access denied");
        row.DateText.ShouldBe("20/11/2026");
        row.TimeText.ShouldBe("12:00");
        queue.HasDeadLetters.ShouldBeTrue();

        await row.RetryCommand.ExecuteAsync(null);

        client.Sent.ShouldBe([new RetryOperation(first.OperationId)]);
        queue.DeadLetters.Select(item => item.OperationId).ShouldBe([second.OperationId]);

        client.DeadLettersReply = Reply();
        await queue.DeadLetters.Single().IgnoreCommand.ExecuteAsync(null);

        client.Sent.ShouldBe([new RetryOperation(first.OperationId), new IgnoreOperation(second.OperationId)]);
        queue.DeadLetters.ShouldBeEmpty();
        queue.HasDeadLetters.ShouldBeFalse();
        queue.ErrorMessage.ShouldBeNull();
    }

    [Fact]
    public async Task show_the_reason_when_the_daemon_rejects_an_action()
    {
        var dead = DeadLetter("access denied");
        var client = new FakeIpcClient([], available: true) { CommandReply = new Ok<CommandResult, IpcError>(new CommandResult(CommandOutcome.Rejected, "That operation is gone.")), DeadLettersReply = Reply(dead) };
        using var host = OperationScreensHost.Create(client);
        var queue = host.Screen<QueueViewModel>();
        host.Services.GetRequiredService<ConnectionViewModel>().DeadLetters.Add(dead);

        await queue.IgnoreAsync(dead.OperationId, Token);

        queue.ErrorMessage.ShouldBe("That operation is gone.");
        queue.DeadLetters.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task honour_cancellation_of_an_action()
    {
        var dead = DeadLetter("access denied");
        var client = new FakeIpcClient([], available: true);
        using var host = OperationScreensHost.Create(client);
        var queue = host.Screen<QueueViewModel>();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => queue.RetryAsync(dead.OperationId, cancelled.Token));
        await Should.ThrowAsync<OperationCanceledException>(() => queue.IgnoreAsync(dead.OperationId, cancelled.Token));

        client.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task add_the_next_page_of_dead_letters_below_those_shown()
    {
        var first = DeadLetter("access denied");
        var second = DeadLetter("corrupt file");
        var client = new FakeIpcClient([], available: true) { DeadLettersReply = new Ok<DeadLettersView, IpcError>(new DeadLettersView(2, [second])) };
        using var host = OperationScreensHost.Create(client);
        var queue = host.Screen<QueueViewModel>();
        host.Services.GetRequiredService<ConnectionViewModel>().ReplaceDeadLetters(new DeadLettersView(2, [first]));
        queue.CanLoadMore.ShouldBeTrue();

        await queue.LoadMoreCommand.ExecuteAsync(null);

        queue.DeadLetters.Select(row => row.OperationId).ShouldBe([first.OperationId, second.OperationId]);
        queue.CanLoadMore.ShouldBeFalse();
        queue.ErrorMessage.ShouldBeNull();
    }

    private static Result<DeadLettersView, IpcError> Page(int total, params DeadLetterView[] views) => new Ok<DeadLettersView, IpcError>(new DeadLettersView(total, views));

    [Fact]
    public void offer_every_resolution_type_with_a_text_in_every_language()
    {
        using var host = OperationScreensHost.Create();
        var queue = host.Screen<QueueViewModel>();

        queue.ResolutionChoices.Select(choice => choice.Value).ShouldBe(Enum.GetValues<DeadLetterResolution>());
        queue.ResolutionChoices.Select(choice => choice.Text).ShouldBe(["Retry", "Ignore"]);
        queue.SelectedResolution.Value.ShouldBe(DeadLetterResolution.Retry);
        foreach (var language in new[] { "en-GB", "es-ES" })
        {
            var strings = LocalisationCatalogue.Load(typeof(LocalisationCatalogue).Assembly, language).ShouldBeOfType<Ok<IReadOnlyDictionary<string, string>, LocalisationError>>().Value;
            foreach (var resolution in Enum.GetValues<DeadLetterResolution>())
            {
                strings.ShouldContainKey($"Queue.DeadLetters.{resolution}");
                strings[$"Queue.DeadLetters.ResolveAll.Confirm.{resolution}"].ShouldContain("{count}");
            }
        }
    }

    [Fact]
    public void translate_every_queue_text_into_spanish()
    {
        IReadOnlyDictionary<string, string> Load(string language) => LocalisationCatalogue.Load(typeof(LocalisationCatalogue).Assembly, language).ShouldBeOfType<Ok<IReadOnlyDictionary<string, string>, LocalisationError>>().Value;
        var english = Load("en-GB");
        var spanish = Load("es-ES");

        english.Keys.Where(key => key.StartsWith("Queue.", StringComparison.Ordinal) && key != "Queue.Glyph" && spanish[key] == english[key]).ShouldBeEmpty();
    }

    [Fact]
    public void rebuild_the_texts_when_the_language_changes_keeping_the_chosen_resolution()
    {
        using var host = OperationScreensHost.Create();
        var queue = host.Screen<QueueViewModel>();
        host.Services.GetRequiredService<ConnectionViewModel>().ReplaceDeadLetters(new DeadLettersView(1, [DeadLetter("access denied")]));
        queue.SelectedResolution = queue.ResolutionChoices[1];

        host.Services.GetRequiredService<ILocalisationService>().Use("es-ES");
        queue.RefreshTexts();

        queue.SelectedResolution.ShouldBe(new ResolutionChoice(DeadLetterResolution.Ignore, "Ignorar"));
        queue.DeadLetters.ShouldHaveSingleItem().TypeText.ShouldBe("Subir archivo");
    }

    [Fact]
    public async Task ask_before_resolving_all_with_the_count_the_daemon_holds_now()
    {
        var shown = DeadLetter("access denied");
        var client = new FakeIpcClient([], available: true) { DeadLettersReply = Page(17, shown) };
        using var host = OperationScreensHost.Create(client);
        var queue = host.Screen<QueueViewModel>();
        host.Services.GetRequiredService<ConnectionViewModel>().ReplaceDeadLetters(new DeadLettersView(1, [shown]));
        queue.SelectedResolution = queue.ResolutionChoices[1];

        await queue.RequestResolveAllCommand.ExecuteAsync(null);

        client.Sent.ShouldBeEmpty();
        queue.IsConfirmingResolveAll.ShouldBeTrue();
        queue.ResolveAllConfirmationText.ShouldContain("Ignore all 17");
        queue.ResolveAllConfirmationText.ShouldContain("permanently");
    }

    [Fact]
    public async Task send_the_confirmed_resolution_and_count_once_including_dead_letters_not_loaded()
    {
        var shown = DeadLetter("access denied");
        var client = new FakeIpcClient([], available: true) { DeadLettersReply = Page(300, shown) };
        using var host = OperationScreensHost.Create(client);
        var queue = host.Screen<QueueViewModel>();
        await queue.RequestResolveAllCommand.ExecuteAsync(null);
        queue.SelectedResolution = queue.ResolutionChoices[1];
        host.Services.GetRequiredService<ConnectionViewModel>().ReplaceDeadLetters(new DeadLettersView(301, [shown]));
        client.DeadLettersReply = Reply();

        await queue.ConfirmResolveAllCommand.ExecuteAsync(null);
        await queue.ConfirmResolveAllCommand.ExecuteAsync(null);

        client.Sent.ShouldBe([new ResolveAllDeadLetters(DeadLetterResolution.Retry, 300)]);
        queue.IsConfirmingResolveAll.ShouldBeFalse();
        queue.HasDeadLetters.ShouldBeFalse();
        queue.ErrorMessage.ShouldBeNull();
    }

    [Fact]
    public async Task send_nothing_after_cancel()
    {
        var client = new FakeIpcClient([], available: true) { DeadLettersReply = Reply(DeadLetter("access denied")) };
        using var host = OperationScreensHost.Create(client);
        var queue = host.Screen<QueueViewModel>();
        await queue.RequestResolveAllCommand.ExecuteAsync(null);

        queue.CancelResolveAllCommand.Execute(null);
        await queue.ConfirmResolveAllCommand.ExecuteAsync(null);

        queue.IsConfirmingResolveAll.ShouldBeFalse();
        client.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task ask_again_with_the_new_count_when_the_daemon_refuses_a_changed_count()
    {
        var dead = DeadLetter("access denied");
        var client = new FakeIpcClient([], available: true) { DeadLettersReply = Page(2, dead), CommandReply = new Ok<CommandResult, IpcError>(new CommandResult(CommandOutcome.Rejected, "The count changed.")) };
        using var host = OperationScreensHost.Create(client);
        var queue = host.Screen<QueueViewModel>();
        await queue.RequestResolveAllCommand.ExecuteAsync(null);
        client.DeadLettersReply = Page(3, dead);

        await queue.ConfirmResolveAllCommand.ExecuteAsync(null);

        queue.IsConfirmingResolveAll.ShouldBeTrue();
        queue.ResolveAllConfirmationText.ShouldContain("3");
        queue.ErrorMessage.ShouldBe("The number of failed operations changed, so nothing was done.");
        client.Sent.ShouldBe([new ResolveAllDeadLetters(DeadLetterResolution.Retry, 2)]);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(0)]
    public async Task show_the_daemons_reason_when_asking_again_would_not_help(int totalAfter)
    {
        var dead = DeadLetter("access denied");
        var client = new FakeIpcClient([], available: true) { DeadLettersReply = Page(2, dead), CommandReply = new Ok<CommandResult, IpcError>(new CommandResult(CommandOutcome.Rejected, "The database failed.")) };
        using var host = OperationScreensHost.Create(client);
        var queue = host.Screen<QueueViewModel>();
        await queue.RequestResolveAllCommand.ExecuteAsync(null);
        client.DeadLettersReply = totalAfter == 0 ? Reply() : Page(totalAfter, dead);

        await queue.ConfirmResolveAllCommand.ExecuteAsync(null);

        queue.IsConfirmingResolveAll.ShouldBeFalse();
        queue.ErrorMessage.ShouldBe("The database failed.");
    }

    [Fact]
    public async Task not_ask_when_the_count_cannot_be_read()
    {
        var client = new FakeIpcClient([], available: true) { DeadLettersReply = new Fail<DeadLettersView, IpcError>(new HandlerFailed("The dead letters could not be read.")) };
        using var host = OperationScreensHost.Create(client);
        var queue = host.Screen<QueueViewModel>();

        await queue.RequestResolveAllCommand.ExecuteAsync(null);

        queue.IsConfirmingResolveAll.ShouldBeFalse();
        queue.ErrorMessage.ShouldBe("The dead letters could not be read.");
    }

    [Fact]
    public async Task drop_the_question_when_no_dead_letter_is_left()
    {
        var client = new FakeIpcClient([], available: true) { DeadLettersReply = Reply(DeadLetter("access denied")) };
        using var host = OperationScreensHost.Create(client);
        var queue = host.Screen<QueueViewModel>();
        await queue.RequestResolveAllCommand.ExecuteAsync(null);

        host.Services.GetRequiredService<ConnectionViewModel>().ReplaceDeadLetters(new DeadLettersView(0, []));

        queue.IsConfirmingResolveAll.ShouldBeFalse();
    }

    [Fact]
    public async Task honour_cancellation_when_resolving_all()
    {
        var client = new FakeIpcClient([], available: true) { DeadLettersReply = Reply(DeadLetter("access denied")) };
        using var host = OperationScreensHost.Create(client);
        var queue = host.Screen<QueueViewModel>();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => queue.RequestResolveAllAsync(cancelled.Token));
        await queue.RequestResolveAllAsync(Token);
        await Should.ThrowAsync<OperationCanceledException>(() => queue.ConfirmResolveAllAsync(cancelled.Token));

        client.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task reload_the_dead_letters_from_the_daemon_when_opened()
    {
        var dead = DeadLetter("access denied");
        using var host = OperationScreensHost.Create(new FakeIpcClient([], available: true) { DeadLettersReply = Reply(dead) });
        var queue = host.Screen<QueueViewModel>();

        queue.OnNavigatedTo(null);
        await Task.Run(async () =>
        {
            while (!queue.HasDeadLetters) await Task.Delay(10, Token);
        }, Token).WaitAsync(TimeSpan.FromSeconds(5), Token);

        queue.DeadLetters.ShouldHaveSingleItem().OperationId.ShouldBe(dead.OperationId);
    }

    [Fact]
    public async Task keep_the_dead_letters_shown_when_a_refresh_fails()
    {
        var dead = DeadLetter("access denied");
        var client = new FakeIpcClient([], available: true) { DeadLettersReply = new Fail<DeadLettersView, IpcError>(new HandlerFailed("The dead letters could not be read.")) };
        using var host = OperationScreensHost.Create(client);
        var queue = host.Screen<QueueViewModel>();
        host.Services.GetRequiredService<ConnectionViewModel>().DeadLetters.Add(dead);

        await queue.RefreshAsync(Token);

        queue.ErrorMessage.ShouldBe("The dead letters could not be read.");
        queue.DeadLetters.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task honour_cancellation_when_refreshing()
    {
        using var host = OperationScreensHost.Create(new FakeIpcClient([], available: true));
        var queue = host.Screen<QueueViewModel>();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => queue.RefreshAsync(cancelled.Token));
    }

    [Fact]
    public async Task honour_cancellation_when_loading_more()
    {
        using var host = OperationScreensHost.Create(new FakeIpcClient([], available: true));
        var queue = host.Screen<QueueViewModel>();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => queue.LoadMoreAsync(cancelled.Token));
    }
}
