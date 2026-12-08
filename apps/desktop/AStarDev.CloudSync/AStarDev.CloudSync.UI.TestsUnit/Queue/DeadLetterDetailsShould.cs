using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.UI.Queue;
using AStarDev.CloudSync.UI.TestsUnit.TestSupport;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AStarDev.CloudSync.UI.TestsUnit.Queue;

public sealed class DeadLetterDetailsShould
{
    private const string Page = "https://astardevelopment.co.uk/errors/CS-PORTS-0004";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string Recorded(string link = Page) => $"Permanent {{ Message = access denied, Code = CS-PORTS-0004, HelpLink = {link} }}";

    private static DeadLetterView DeadLetter(string? error = null, string path = "Docs/a.txt", string account = "Ada") => new(Guid.NewGuid(), Guid.NewGuid(), path, "UploadFile", 5, error ?? Recorded(), new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero), account);

    private static DeadLettersView View(int total, params DeadLetterView[] views) => new(total, views);

    private static Result<DeadLettersView, IpcError> Reply(int total, params DeadLetterView[] views) => new Ok<DeadLettersView, IpcError>(View(total, views));

    private static (QueueViewModel Queue, ConnectionViewModel Connection) Open(IHost host, int total, params DeadLetterView[] views)
    {
        var queue = host.Screen<QueueViewModel>();
        var connection = host.Services.GetRequiredService<ConnectionViewModel>();
        connection.ReplaceDeadLetters(View(total, views));
        queue.DeadLetters[0].DetailsCommand.Execute(null);

        return (queue, connection);
    }

    [Fact]
    public void show_every_field_of_its_card_without_changing_the_operation()
    {
        var dead = DeadLetter();
        var client = new FakeIpcClient([], available: true);
        using var host = OperationScreensHost.Create(client);

        var (queue, _) = Open(host, 1, dead);

        queue.HasDeadLetterDetails.ShouldBeTrue();
        var details = queue.DeadLetterDetails.ShouldNotBeNull();
        details.TypeText.ShouldBe("Upload file");
        details.FullPath.ShouldBe("Docs/a.txt");
        details.AccountName.ShouldBe("Ada");
        details.Attempts.ShouldBe("5");
        details.DateText.ShouldBe("20/11/2026");
        details.TimeText.ShouldBe("12:00");
        details.OperationId.ShouldBe(dead.OperationId);
        details.ItemId.ShouldBe(dead.ItemId);
        details.IsRecordedError.ShouldBeTrue();
        details.Message.ShouldBe("access denied");
        details.Code.ShouldBe("CS-PORTS-0004");
        details.RecordedLink.ShouldBe(Page);
        details.HasLink.ShouldBeTrue();
        details.RecordedText.ShouldBe(dead.LastError);
        client.Sent.ShouldBeEmpty();
        queue.DeadLetters.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("http://example.com/help")]
    [InlineData("file:///etc/passwd")]
    public void show_a_link_that_is_not_https_as_text_only(string link)
    {
        using var host = OperationScreensHost.Create();

        var details = Open(host, 1, DeadLetter(Recorded(link))).Queue.DeadLetterDetails.ShouldNotBeNull();

        details.RecordedLink.ShouldBe(link);
        details.HasLink.ShouldBeFalse();
    }

    [Fact]
    public void show_unrecognised_error_text_only_as_the_full_recorded_error()
    {
        using var host = OperationScreensHost.Create();

        var details = Open(host, 1, DeadLetter("<b>disk full</b>", path: "", account: "")).Queue.DeadLetterDetails.ShouldNotBeNull();

        details.IsRecordedError.ShouldBeFalse();
        details.RecordedText.ShouldBe("<b>disk full</b>");
        details.HasPath.ShouldBeFalse();
        details.HasAccount.ShouldBeFalse();
    }

    [Fact]
    public void hide_when_closed()
    {
        using var host = OperationScreensHost.Create();
        var (queue, _) = Open(host, 1, DeadLetter());

        queue.CloseDeadLetterDetailsCommand.Execute(null);

        queue.HasDeadLetterDetails.ShouldBeFalse();
        queue.DeadLetterDetails.ShouldBeNull();
    }

    [Fact]
    public void stay_open_on_the_same_row_through_a_refresh_that_still_lists_the_operation()
    {
        var dead = DeadLetter();
        using var host = OperationScreensHost.Create();
        var (queue, connection) = Open(host, 1, dead);
        var shown = queue.DeadLetterDetails;

        connection.ReplaceDeadLetters(View(2, dead, DeadLetter()));

        queue.DeadLetterDetails.ShouldBeSameAs(shown);
    }

    [Fact]
    public void show_what_the_daemon_reports_now_for_the_open_operation()
    {
        var dead = DeadLetter();
        using var host = OperationScreensHost.Create();
        var (queue, connection) = Open(host, 1, dead);

        connection.ReplaceDeadLetters(View(1, dead with { Attempts = 6 }));

        queue.DeadLetterDetails.ShouldNotBeNull().Attempts.ShouldBe("6");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void close_when_the_whole_list_no_longer_holds_the_operation(int others)
    {
        using var host = OperationScreensHost.Create();
        var (queue, connection) = Open(host, 1, DeadLetter());

        connection.ReplaceDeadLetters(View(others, [.. Enumerable.Range(0, others).Select(_ => DeadLetter())]));

        queue.HasDeadLetterDetails.ShouldBeFalse();
    }

    [Fact]
    public void stay_open_when_only_a_first_page_without_the_operation_arrives()
    {
        var dead = DeadLetter();
        using var host = OperationScreensHost.Create();
        var (queue, connection) = Open(host, 2, dead);

        connection.ReplaceDeadLetters(View(2, DeadLetter()));

        queue.DeadLetterDetails.ShouldNotBeNull().OperationId.ShouldBe(dead.OperationId);
    }

    [Fact]
    public async Task stay_open_when_more_are_loaded()
    {
        var dead = DeadLetter();
        var client = new FakeIpcClient([], available: true) { DeadLettersReply = Reply(2, DeadLetter()) };
        using var host = OperationScreensHost.Create(client);
        var (queue, _) = Open(host, 2, dead);

        await queue.LoadMoreAsync(Token);

        queue.DeadLetterDetails.ShouldNotBeNull().OperationId.ShouldBe(dead.OperationId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task close_when_its_operation_is_retried_or_ignored_even_if_more_pages_remain(bool ignore)
    {
        var dead = DeadLetter();
        var client = new FakeIpcClient([], available: true) { DeadLettersReply = Reply(900, DeadLetter()) };
        using var host = OperationScreensHost.Create(client);
        var (queue, _) = Open(host, 901, dead);

        await (ignore ? queue.IgnoreAsync(dead.OperationId, Token) : queue.RetryAsync(dead.OperationId, Token));

        queue.HasDeadLetterDetails.ShouldBeFalse();
    }

    [Fact]
    public async Task stay_open_when_another_operation_is_retried()
    {
        var dead = DeadLetter();
        var client = new FakeIpcClient([], available: true) { DeadLettersReply = Reply(1, dead) };
        using var host = OperationScreensHost.Create(client);
        var (queue, _) = Open(host, 2, dead, DeadLetter());

        await queue.DeadLetters[1].RetryCommand.ExecuteAsync(null);

        queue.DeadLetterDetails.ShouldNotBeNull().OperationId.ShouldBe(dead.OperationId);
    }

    [Fact]
    public async Task stay_open_when_the_daemon_rejects_the_decision()
    {
        var dead = DeadLetter();
        var client = new FakeIpcClient([], available: true) { CommandReply = new Ok<CommandResult, IpcError>(new CommandResult(CommandOutcome.Rejected, "No.")) };
        using var host = OperationScreensHost.Create(client);
        var (queue, _) = Open(host, 1, dead);

        await queue.IgnoreAsync(dead.OperationId, Token);

        queue.HasDeadLetterDetails.ShouldBeTrue();
    }

    [Theory]
    [InlineData(CommandOutcome.Accepted, false)]
    [InlineData(CommandOutcome.Rejected, true)]
    public async Task close_on_resolve_all_only_when_the_daemon_accepts_it(CommandOutcome outcome, bool open)
    {
        var dead = DeadLetter();
        var client = new FakeIpcClient([], available: true) { DeadLettersReply = Reply(900, dead), CommandReply = new Ok<CommandResult, IpcError>(new CommandResult(outcome, "No.")) };
        using var host = OperationScreensHost.Create(client);
        var (queue, _) = Open(host, 900, dead);
        await queue.RequestResolveAllAsync(Token);
        queue.HasDeadLetterDetails.ShouldBeTrue();
        client.DeadLettersReply = Reply(900, DeadLetter());

        await queue.ConfirmResolveAllAsync(Token);

        queue.HasDeadLetterDetails.ShouldBe(open);
    }

    [Fact]
    public void reword_the_open_panel_when_the_language_changes()
    {
        using var host = OperationScreensHost.Create();
        var (queue, _) = Open(host, 1, DeadLetter());

        host.Services.GetRequiredService<ILocalisationService>().Use("es-ES");
        queue.RefreshTexts();

        queue.DeadLetterDetails.ShouldNotBeNull().TypeText.ShouldBe("Subir archivo");
    }
}
