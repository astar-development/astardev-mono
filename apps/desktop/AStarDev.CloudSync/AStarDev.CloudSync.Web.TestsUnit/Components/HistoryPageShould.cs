using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.Web.Components.Pages;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Web.TestsUnit.Components;

public sealed class HistoryPageShould : WebComponentContext
{
    [Fact]
    public void show_history_operations_and_download_the_export()
    {
        var operation = new HistoryEntryView(Guid.NewGuid(), "OneDrive", "UploadFile", "Completed", DateTimeOffset.UtcNow, "Docs/a.txt", 1024);
        var client = new FakeIpcClient([], available: true)
        {
            HistoryReply = new Ok<HistoryView, IpcError>(new HistoryView([operation]))
        };
        UseClient(client);
        var page = Render<HistoryPage>();

        page.WaitForAssertion(() => page.FindAll(".operation-row").ShouldHaveSingleItem());
        page.Find(".operation-row").Click();
        page.Find(".operation-details").TextContent.ShouldContain(operation.OperationId.ToString());
        page.Find(".operation-details button").Click();
        page.FindAll(".operation-details").ShouldBeEmpty();

        page.Find(".operation-filters").TextContent.ShouldContain("Provider");
        page.Find(".operation-export button").Click();

        var download = JSInterop.VerifyInvoke("cloudSync.download");
        download.Arguments[0].ShouldBe("history.csv");
    }
}
