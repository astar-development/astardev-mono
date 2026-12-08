using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.Web.Components.Pages;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Web.TestsUnit.Components;

public sealed class QueuePageShould : WebComponentContext
{
    [Fact]
    public void show_live_operations_and_dead_letters()
    {
        var dead = DeadLetter("access denied");
        var client = ClientWithDeadLetters(dead);
        UseClient(client);
        var page = Render<QueuePage>();
        var queued = new QueuedOperationView(Guid.NewGuid(), "OneDrive", "UploadFile", "Running", "running.txt", 1, DateTimeOffset.UtcNow);

        page.InvokeAsync(() => Connection.Queue = new QueueView(0, 1, 0, 0, [queued], []));

        page.WaitForAssertion(() =>
        {
            page.FindAll(".operation-row").ShouldHaveSingleItem().TextContent.ShouldContain("running.txt");
            page.FindAll(".dead-letter").ShouldHaveSingleItem().TextContent.ShouldContain("access denied");
        });
    }

    [Fact]
    public void filter_the_active_operation_list()
    {
        var client = ClientWithDeadLetters();
        UseClient(client);
        var page = Render<QueuePage>();
        var running = new QueuedOperationView(Guid.NewGuid(), "OneDrive", "UploadFile", "Running", "running.txt", 1, DateTimeOffset.UtcNow);
        page.InvokeAsync(() => Connection.Queue = new QueueView(0, 1, 0, 0, [running], []));
        page.WaitForAssertion(() => page.FindAll(".operation-row").ShouldHaveSingleItem());
        page.Find(".operation-filters").TextContent.ShouldContain("Status");

        page.FindAll(".operation-filters select")[2].Change("1");

        page.FindAll(".operation-row").ShouldBeEmpty();
        page.FindAll(".operation-filters select")[2].Change("0");
        page.FindAll(".operation-row").ShouldHaveSingleItem();
    }

    [Fact]
    public void ask_for_confirmation_before_resolving_all_dead_letters()
    {
        var client = ClientWithDeadLetters(DeadLetter("access denied"));
        UseClient(client);
        var page = Render<QueuePage>();
        page.WaitForAssertion(() => page.FindAll(".dead-letter").ShouldHaveSingleItem());

        page.Find(".resolve-all").Click();

        page.Find(".resolve-all-confirmation").TextContent.ShouldContain("Retry the 1 failed operation");
        client.Sent.ShouldBeEmpty();

        client.DeadLettersReply = new Ok<DeadLettersView, IpcError>(new DeadLettersView(0, []));
        page.Find(".resolve-all-confirm").Click();

        page.WaitForAssertion(() => page.FindAll(".dead-letter").ShouldBeEmpty());
        client.Sent.ShouldHaveSingleItem().ShouldBeOfType<ResolveAllDeadLetters>().ExpectedTotal.ShouldBe(1);
    }

    [Fact]
    public void retry_a_dead_letter_through_the_shared_view_model()
    {
        var dead = DeadLetter("access denied");
        var client = ClientWithDeadLetters(dead);
        UseClient(client);
        var page = Render<QueuePage>();
        page.WaitForAssertion(() => page.FindAll(".dead-letter").ShouldHaveSingleItem());
        client.DeadLettersReply = new Ok<DeadLettersView, IpcError>(new DeadLettersView(0, []));

        page.Find(".dead-letter-retry").Click();

        page.WaitForAssertion(() => page.FindAll(".dead-letter").ShouldBeEmpty());
        client.Sent.ShouldHaveSingleItem().ShouldBe(new RetryOperation(dead.OperationId));
    }

    [Fact]
    public void open_a_dead_letter_help_page_through_the_web_uri_launcher()
    {
        const string help = "https://astardevelopment.co.uk/errors/CS-PORTS-0004";
        var client = ClientWithDeadLetters(DeadLetter($"Permanent {{ Message = access denied, Code = CS-PORTS-0004, HelpLink = {help} }}"));
        UseClient(client);
        var page = Render<QueuePage>();
        page.WaitForAssertion(() => page.FindAll(".dead-letter-help").ShouldHaveSingleItem());

        page.Find(".dead-letter-help").Click();

        JSInterop.VerifyInvoke("cloudSync.openTab").Arguments[0].ShouldBe(help);
    }

    [Fact]
    public void show_and_close_dead_letter_details()
    {
        var client = ClientWithDeadLetters(DeadLetter("access denied"));
        UseClient(client);
        var page = Render<QueuePage>();
        page.WaitForAssertion(() => page.FindAll(".dead-letter").ShouldHaveSingleItem());

        page.Find(".dead-letter-actions button:last-child").Click();

        page.Find(".dead-letter-details").TextContent.ShouldContain("Warning details");
        page.Find(".dead-letter-details").TextContent.ShouldContain("Operation id");
        page.Find(".dead-letter-details button").Click();
        page.FindAll(".dead-letter-details").ShouldBeEmpty();
    }

    private ConnectionViewModel Connection => Services.GetRequiredService<ConnectionViewModel>();

    private static FakeIpcClient ClientWithDeadLetters(DeadLetterView? dead = null)
        => new([], available: true)
        {
            DeadLettersReply = new Ok<DeadLettersView, IpcError>(new DeadLettersView(dead is null ? 0 : 1, dead is null ? [] : [dead]))
        };

    private static DeadLetterView DeadLetter(string error)
        => new(Guid.NewGuid(), Guid.NewGuid(), "Docs/a.txt", "UploadFile", 3, error, DateTimeOffset.UtcNow, "Ada");

}
