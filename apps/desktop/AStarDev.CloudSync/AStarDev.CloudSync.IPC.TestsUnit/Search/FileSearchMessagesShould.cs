using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.IPC.TestsUnit.Search;

public sealed class FileSearchMessagesShould
{
    [Fact]
    public void carry_a_search_across_the_wire()
    {
        var term = Guid.NewGuid();

        var read = IpcJson.FromElement<SearchFiles>(IpcJson.ToElement(new SearchFiles("a", 1, null, [term], FileSearchOrder.Size, true, 100, 50, "storm")).ShouldSucceed()).ShouldSucceed();

        (read.Name, read.LargerThan, read.SmallerThan, read.Sort, read.Descending, read.Skip, read.Take).ShouldBe(("a", 1L, null, FileSearchOrder.Size, true, 100, 50));
        read.TermIds.ShouldBe([term]);
        read.Term.ShouldBe("storm");
    }

    [Fact]
    public void carry_each_category_with_its_terms_and_their_file_counts()
    {
        var category = Guid.NewGuid();
        var term = Guid.NewGuid();

        var read = IpcJson.FromElement<SearchCategoriesView>(IpcJson.ToElement(new SearchCategoriesView([new SearchCategoryView(category, "Weather", [new SearchTermView(term, "storm", 42)])])).ShouldSucceed()).ShouldSucceed();

        var weather = read.Categories.ShouldHaveSingleItem();
        (weather.Id, weather.Name).ShouldBe((category, "Weather"));
        var storm = weather.Terms.ShouldHaveSingleItem();
        (storm.Id, storm.Text, storm.FileCount).ShouldBe((term, "storm", 42));
    }

    [Fact]
    public void keep_user_text_out_of_logs()
    {
        new SearchFiles("secret", null, null, [], Term: "secret").ToString().ShouldNotContain("secret");
        new FileSearchResultView(Guid.NewGuid(), "secret", 1, [], "secret", "secret", "secret").ToString().ShouldNotContain("secret");
        new SearchTermView(Guid.NewGuid(), "secret", 1).ToString().ShouldNotContain("secret");
    }
}
