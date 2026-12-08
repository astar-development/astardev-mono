using System.Text;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.UI.Classifications;
using AStarDev.CloudSync.UI.TestsUnit.TestSupport;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.UI.TestsUnit.Classifications;

public sealed class ClassificationTransferShould : IDisposable
{
    private readonly string path = Path.Combine(Path.GetTempPath(), $"cloudsync-transfer-{Guid.NewGuid():N}.json");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => File.Delete(path);

    [Fact]
    public async Task join_the_export_parts_into_the_chosen_file()
    {
        var client = new FakeIpcClient([], available: true) { ClassificationExportReply = query => new Ok<ClassificationExportPartView, IpcError>(new ClassificationExportPartView(Encoding.UTF8.GetBytes(query.Part == 0 ? "{\"a\":" : "1}"), 2)) };
        using var host = OperationScreensHost.Create(client, filePicker: new FakeFilePicker(path));
        var transfer = host.Screen<ClassificationsViewModel>().Transfer;

        await transfer.ExportCommand.ExecuteAsync(null);

        (await File.ReadAllTextAsync(path, Token)).ShouldBe("{\"a\":1}");
        transfer.ErrorMessage.ShouldBeNull();
    }

    [Fact]
    public async Task write_no_file_and_show_why_when_the_export_fails()
    {
        var client = new FakeIpcClient([], available: true) { ClassificationExportReply = _ => new Fail<ClassificationExportPartView, IpcError>(new HandlerFailed("database broke")) };
        using var host = OperationScreensHost.Create(client, filePicker: new FakeFilePicker(path));
        var transfer = host.Screen<ClassificationsViewModel>().Transfer;

        await transfer.ExportCommand.ExecuteAsync(null);

        File.Exists(path).ShouldBeFalse();
        transfer.ErrorMessage.ShouldNotBeNull().ShouldContain("database broke");
    }

    [Fact]
    public async Task send_the_chosen_file_in_parts_and_read_the_terms_again_without_reclassifying()
    {
        var content = new byte[ClassificationTransferLimits.PartSize + 3];
        Random.Shared.NextBytes(content);
        await File.WriteAllBytesAsync(path, content, Token);
        List<string> calls = [];
        var client = new FakeIpcClient(calls, available: true);
        using var host = OperationScreensHost.Create(client, filePicker: new FakeFilePicker(path));

        await host.Screen<ClassificationsViewModel>().Transfer.ImportCommand.ExecuteAsync(null);

        var sent = client.Sent.Cast<ImportClassification>().ToList();
        sent.Select(command => (command.Part, command.Parts)).ShouldBe([(0, 2), (1, 2)]);
        sent.Select(command => command.ImportId).Distinct().Count().ShouldBe(1);
        sent.SelectMany(command => command.Content).ToArray().ShouldBe(content);
        calls.ShouldContain("query");
    }

    [Fact]
    public async Task say_how_many_categories_and_terms_an_import_added_or_updated()
    {
        await File.WriteAllTextAsync(path, "{}", Token);
        var client = new FakeIpcClient([], available: true) { ImportSummaryReply = new Ok<ClassificationImportSummaryView, IpcError>(new ClassificationImportSummaryView(2, 7)) };
        using var host = OperationScreensHost.Create(client, filePicker: new FakeFilePicker(path));
        var transfer = host.Screen<ClassificationsViewModel>().Transfer;

        await transfer.ImportCommand.ExecuteAsync(null);

        transfer.SuccessMessage.ShouldBe("Import finished. Categories added: 2. Terms added or updated: 7.");
        transfer.ErrorMessage.ShouldBeNull();

        client.CommandReply = new Ok<CommandResult, IpcError>(new CommandResult(CommandOutcome.ValidationError, "Not an export."));
        await transfer.ImportCommand.ExecuteAsync(null);

        transfer.SuccessMessage.ShouldBeNull();
    }

    [Fact]
    public async Task show_the_daemons_reason_when_the_file_is_invalid()
    {
        await File.WriteAllTextAsync(path, "nonsense", Token);
        var client = new FakeIpcClient([], available: true) { CommandReply = new Ok<CommandResult, IpcError>(new CommandResult(CommandOutcome.ValidationError, "Not an export.")) };
        using var host = OperationScreensHost.Create(client, filePicker: new FakeFilePicker(path));
        var transfer = host.Screen<ClassificationsViewModel>().Transfer;

        await transfer.ImportCommand.ExecuteAsync(null);

        transfer.ErrorMessage.ShouldBe("Not an export.");
    }

    [Fact]
    public async Task show_an_error_and_send_nothing_when_the_file_cannot_be_read()
    {
        var client = new FakeIpcClient([], available: true);
        using var host = OperationScreensHost.Create(client, filePicker: new FakeFilePicker(path));
        var transfer = host.Screen<ClassificationsViewModel>().Transfer;

        await transfer.ImportCommand.ExecuteAsync(null);

        transfer.ErrorMessage.ShouldNotBeNull().ShouldContain(path);
        client.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task do_nothing_when_the_dialog_is_dismissed()
    {
        List<string> calls = [];
        using var host = OperationScreensHost.Create(new FakeIpcClient(calls, available: true), filePicker: new FakeFilePicker(null));
        var transfer = host.Screen<ClassificationsViewModel>().Transfer;

        await transfer.ImportCommand.ExecuteAsync(null);
        await transfer.ExportCommand.ExecuteAsync(null);

        calls.ShouldBeEmpty();
        transfer.ErrorMessage.ShouldBeNull();
    }
}
