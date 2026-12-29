using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Platform;
using AStarDev.CloudSync.Presentation.SyncScopes;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.Web.Components.Pages;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Web.TestsUnit.Components;

public sealed class FolderTreeNodeShould : WebComponentContext
{
    [Fact]
    public async Task show_a_file_with_a_tick_box_and_nothing_to_expand()
    {
        var client = new FakeIpcClient([], available: true)
        {
            FoldersReply = _ => new Ok<RemoteFoldersView, IpcError>(new RemoteFoldersView(1, [new RemoteFolderView("a", "a.txt") { IsFile = true }]))
        };
        var selection = new ScopeSelectionViewModel(() => client, Services.GetRequiredService<IFolderPicker>()) { AccountId = FakeIpcClient.KnownAccount };
        var tree = new FolderTreeViewModel(() => client, selection);
        await tree.RefreshAsync(Xunit.TestContext.Current.CancellationToken);

        var node = Render<FolderTreeNode>(parameters => parameters.Add(row => row.Node, tree.Roots[0]));
        node.Find("input[type=checkbox]").Change(true);

        node.FindAll(".folder-expand").ShouldBeEmpty();
        node.Find(".folder-name").TextContent.ShouldBe("a.txt");
        selection.Scopes.ShouldHaveSingleItem().Path.ShouldBe("a.txt");
    }
}
