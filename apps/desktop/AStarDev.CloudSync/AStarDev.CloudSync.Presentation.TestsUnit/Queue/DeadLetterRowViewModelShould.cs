using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Queue;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AStarDev.CloudSync.Presentation.TestsUnit.Queue;

public sealed class DeadLetterRowViewModelShould
{
    private const string Page = "https://astardevelopment.co.uk/errors/CS-PORTS-0004";
    private const string ItemLine = "Item: 0b7f6e42-6d1d-4487-a0b7-bac62cc4c619";

    private static string Recorded(string message, string link = Page, string type = "Permanent") => $"{type} {{ Message = {message}, Code = CS-PORTS-0004, HelpLink = {link} }}";

    private static DeadLetterRowViewModel Row(IHost host, string? error, string path = "Docs/a.txt", string account = "Ada")
    {
        var queue = host.Services.GetRequiredService<QueueViewModel>();
        host.Services.GetRequiredService<ConnectionViewModel>().ReplaceDeadLetters(new DeadLettersView(1, [new DeadLetterView(Guid.NewGuid(), Guid.Parse("0b7f6e42-6d1d-4487-a0b7-bac62cc4c619"), path, "RenameRemote", 1, error, DateTimeOffset.UnixEpoch, account)]));

        return queue.DeadLetters.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("Transient")]
    [InlineData("AuthenticationFailed")]
    [InlineData("Permanent")]
    [InlineData("InvalidDeltaToken")]
    public void show_a_recorded_error_as_message_and_code_with_its_link(string type)
    {
        using var host = OperationScreensHost.Create();

        var row = Row(host, Recorded("Graph returned 400 Bad Request", type: type));

        row.ErrorText.ShouldBe("Graph returned 400 Bad Request (error code CS-PORTS-0004)");
        row.HasLink.ShouldBeTrue();
        row.LinkText.ShouldBe(Page);
    }

    [Fact]
    public void explain_a_graph_409_as_a_refused_write_not_a_sync_conflict()
    {
        using var host = OperationScreensHost.Create();
        const string explained = "OneDrive refused a write because another change to this path was in progress (HTTP 409). Retry to try again.";

        var row = Row(host, Recorded("Graph returned 409 Conflict", type: "Transient"));

        row.Message.ShouldBe(explained);
        row.ErrorText.ShouldBe($"{explained} (error code CS-PORTS-0004)");
        row.RecordedText.ShouldContain("Graph returned 409 Conflict");
    }

    [Fact]
    public void explain_a_graph_409_in_spanish()
    {
        using var host = OperationScreensHost.Create();
        var row = Row(host, Recorded("Graph returned 409 Conflict", type: "Transient"));

        host.Services.GetRequiredService<ILocalisationService>().Use("es-ES");

        row.Message.ShouldBe("OneDrive rechazó una escritura porque había otro cambio en curso en esta ruta (HTTP 409). Reintente para volver a intentarlo.");
    }

    [Fact]
    public void take_the_link_from_the_end_when_a_multi_line_message_imitates_the_form()
    {
        using var host = OperationScreensHost.Create();
        const string message = "no, Code = CS-EVIL-0001, HelpLink = https://evil.example }\n{code}";

        var row = Row(host, Recorded(message));

        row.ErrorText.ShouldBe($"{message} (error code CS-PORTS-0004)");
        row.LinkText.ShouldBe(Page);
    }

    [Theory]
    [InlineData("http://astardevelopment.co.uk/errors/CS-PORTS-0004")]
    [InlineData("file:///etc/passwd")]
    [InlineData("javascript:alert(1)")]
    [InlineData("/errors/CS-PORTS-0004")]
    public async Task keep_any_other_link_as_plain_text_that_cannot_be_opened(string link)
    {
        var launcher = new FakeUriLauncher();
        using var host = OperationScreensHost.Create(launcher: launcher);

        var row = Row(host, Recorded("refused", link));
        await row.OpenLinkCommand.ExecuteAsync(null);

        row.HasLink.ShouldBeFalse();
        row.ErrorText.ShouldBe($"refused (error code CS-PORTS-0004) {link}");
        launcher.Launched.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("access denied")]
    [InlineData("see https://example.com for help")]
    [InlineData("RateLimited { RetryAfter = 00:00:30, Code = CS-PORTS-0001, HelpLink = https://astardevelopment.co.uk/errors/CS-PORTS-0001 }")]
    [InlineData("Permanent { Message = cut off, Code = CS-PORTS-0004")]
    public void show_unrecognised_text_unchanged_without_a_link(string error)
    {
        using var host = OperationScreensHost.Create();

        var row = Row(host, error);

        row.ErrorText.ShouldBe(error);
        row.HasLink.ShouldBeFalse();
    }

    [Fact]
    public async Task open_the_help_page_through_the_uri_launcher()
    {
        var launcher = new FakeUriLauncher();
        using var host = OperationScreensHost.Create(launcher: launcher);

        await Row(host, Recorded("refused")).OpenLinkCommand.ExecuteAsync(null);

        launcher.Launched.ShouldHaveSingleItem().AbsoluteUri.ShouldBe(Page);
    }

    [Fact]
    public void show_the_path_and_keep_the_item_id()
    {
        using var host = OperationScreensHost.Create();

        var row = Row(host, null);

        row.HasPath.ShouldBeTrue();
        row.PathText.ShouldBe("Path: Docs/a.txt");
        row.ItemText.ShouldBe(ItemLine);
    }

    [Fact]
    public void show_only_the_item_id_when_the_item_is_unknown()
    {
        using var host = OperationScreensHost.Create();

        var row = Row(host, null, string.Empty);

        row.HasPath.ShouldBeFalse();
        row.ItemText.ShouldBe(ItemLine);
    }

    [Fact]
    public void label_the_account()
    {
        using var host = OperationScreensHost.Create();

        var row = Row(host, null);

        row.HasAccount.ShouldBeTrue();
        row.AccountText.ShouldBe("Account: Ada");
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)] // an older daemon sends no account name
    public void hide_the_account_when_the_daemon_names_none(string? account)
    {
        using var host = OperationScreensHost.Create();

        var row = Row(host, null, account: account!);

        row.HasAccount.ShouldBeFalse();
        row.AccountText.ShouldBeEmpty();
    }

    [Fact]
    public void name_each_cards_own_account()
    {
        using var host = OperationScreensHost.Create();
        var queue = host.Services.GetRequiredService<QueueViewModel>();
        DeadLetterView Dead(string account) => new(Guid.NewGuid(), Guid.NewGuid(), "a.txt", "UploadFile", 1, null, DateTimeOffset.UnixEpoch, account);

        host.Services.GetRequiredService<ConnectionViewModel>().ReplaceDeadLetters(new DeadLettersView(2, [Dead("Ada"), Dead("Grace")]));

        queue.DeadLetters.Select(row => row.AccountText).ShouldBe(["Account: Ada", "Account: Grace"]);
    }
}
