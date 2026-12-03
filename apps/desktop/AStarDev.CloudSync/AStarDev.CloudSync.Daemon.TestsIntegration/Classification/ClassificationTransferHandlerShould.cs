using System.Text;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;
using static AStarDev.CloudSync.Daemon.TestsIntegration.ClassificationDaemonTestData;

namespace AStarDev.CloudSync.Daemon.TestsIntegration.Classification;

public sealed class ClassificationTransferHandlerShould
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task send_an_export_larger_than_one_frame_in_parts_and_take_it_back()
    {
        await using var source = await SeededHostAsync(Token);
        var category = (await Categories(source))[0];
        var many = Enumerable.Range(0, 8000).Select(index => new Term(new TermId(Guid.NewGuid()), $"zorblax {index}", category.Id, TermSource.User, TermStatus.Active)).ToList();
        (await source.Services.GetRequiredService<ITermStore>().AddMissingAsync(many, Token)).ShouldBeOfType<Ok<Unit, ClassificationError>>();
        await using var target = await SeededHostAsync(Token);

        var parts = await ExportAsync(source);
        parts.Count.ShouldBeGreaterThan(1);
        var importId = Guid.NewGuid();
        foreach (var (index, content) in parts.Index())
        {
            Outcome(await Handler(target).ImportAsync(new ImportClassification(importId, index, parts.Count, content), Token)).ShouldBe(CommandOutcome.Accepted);
        }

        (await TermCount(target)).ShouldBe(await TermCount(source));
        Handler(target).Summary(new GetClassificationImportSummary(importId)).ShouldBeOfType<Ok<ClassificationImportSummaryView, IpcError>>().Value.ShouldBe(new ClassificationImportSummaryView(0, 8000));
        Handler(target).Summary(new GetClassificationImportSummary(Guid.NewGuid())).ShouldBeOfType<Fail<ClassificationImportSummaryView, IpcError>>();
    }

    [Fact]
    public async Task refuse_an_invalid_file_with_a_message()
    {
        await using var host = await SeededHostAsync(Token);
        var before = await TermCount(host);

        var result = (await Handler(host).ImportAsync(new ImportClassification(Guid.NewGuid(), 0, 1, Encoding.UTF8.GetBytes("nonsense")), Token)).ShouldBeOfType<Ok<CommandResult, IpcError>>().Value;

        result.Outcome.ShouldBe(CommandOutcome.ValidationError);
        result.Message.ShouldNotBeNullOrEmpty();
        (await TermCount(host)).ShouldBe(before);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(0, 0)]
    [InlineData(0, int.MaxValue)]
    [InlineData(-1, 1)]
    public async Task refuse_a_part_that_does_not_fit_an_upload(int part, int parts)
    {
        await using var host = await SeededHostAsync(Token);

        Outcome(await Handler(host).ImportAsync(new ImportClassification(Guid.NewGuid(), part, parts, [1]), Token)).ShouldNotBe(CommandOutcome.Accepted);
    }

    [Fact]
    public async Task fail_a_later_export_part_of_an_unknown_export()
    {
        await using var host = await SeededHostAsync(Token);

        (await Handler(host).ExportAsync(new ExportClassification(Guid.NewGuid(), 1), Token)).ShouldBeOfType<Fail<ClassificationExportPartView, IpcError>>().Error.Value.ShouldBeOfType<HandlerFailed>();
    }

    private static ClassificationTransferHandler Handler(DaemonTestHost host) => host.Services.GetRequiredService<ClassificationTransferHandler>();

    private static async Task<List<byte[]>> ExportAsync(DaemonTestHost host)
    {
        var id = Guid.NewGuid();
        var first = (await Handler(host).ExportAsync(new ExportClassification(id, 0), Token)).ShouldBeOfType<Ok<ClassificationExportPartView, IpcError>>().Value;
        List<byte[]> parts = [first.Content];
        for (var part = 1; part < first.Parts; part++) parts.Add((await Handler(host).ExportAsync(new ExportClassification(id, part), Token)).ShouldBeOfType<Ok<ClassificationExportPartView, IpcError>>().Value.Content);

        return parts;
    }

    private static CommandOutcome Outcome(Result<CommandResult, IpcError> result) => result.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome;

    private static async Task<IReadOnlyList<Category>> Categories(DaemonTestHost host)
        => (await host.Services.GetRequiredService<ICategoryStore>().ListAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<Category>, ClassificationError>>().Value;

    private static async Task<int> TermCount(DaemonTestHost host)
        => (await host.Services.GetRequiredService<ITermStore>().ListAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<Term>, ClassificationError>>().Value.Count;
}
