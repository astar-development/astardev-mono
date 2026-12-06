using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.IPC.TestsUnit.Search;

public sealed class FileSearchMessagesShould
{
    [Fact]
    public void carry_a_search_across_the_wire()
    {
        var category = Guid.NewGuid();

        var read = IpcJson.FromElement<SearchFiles>(IpcJson.ToElement(new SearchFiles("a", 1, null, [category], FileSearchOrder.Size, true, 100, 50, "storm")).ShouldSucceed()).ShouldSucceed();

        (read.Name, read.LargerThan, read.SmallerThan, read.Sort, read.Descending, read.Skip, read.Take).ShouldBe(("a", 1L, null, FileSearchOrder.Size, true, 100, 50));
        read.CategoryIds.ShouldBe([category]);
        read.Term.ShouldBe("storm");
    }

    [Fact]
    public void keep_user_text_out_of_logs()
    {
        new SearchFiles("secret", null, null, [], Term: "secret").ToString().ShouldNotContain("secret");
        new FileSearchResultView(Guid.NewGuid(), "secret", 1, [], "secret", "secret", "secret").ToString().ShouldNotContain("secret");
    }
}
