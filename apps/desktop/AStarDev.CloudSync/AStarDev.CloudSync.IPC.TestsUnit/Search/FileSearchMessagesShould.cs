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
    public void carry_the_account_modified_time_and_images_only_filters_across_the_wire()
    {
        var account = Guid.NewGuid();
        var from = new DateTimeOffset(2024, 6, 1, 0, 0, 0, TimeSpan.FromHours(1));

        var read = IpcJson.FromElement<SearchFiles>(IpcJson.ToElement(new SearchFiles("", null, null, [], AccountId: account, ModifiedFrom: from, ModifiedBefore: from.AddDays(1), ImagesOnly: true, IncludeFolders: true, TermInsideWords: true)).ShouldSucceed()).ShouldSucceed();

        (read.AccountId, read.ModifiedFrom, read.ModifiedBefore, read.ImagesOnly, read.IncludeFolders, read.TermInsideWords).ShouldBe((account, from, from.AddDays(1), true, true, true));
    }

    [Fact]
    public void read_a_search_from_an_older_client_with_no_new_filters()
    {
        var read = IpcJson.FromElement<SearchFiles>(System.Text.Json.JsonDocument.Parse("""{"name":"a","largerThan":null,"smallerThan":null,"termIds":[]}""").RootElement).ShouldSucceed();

        (read.Name, read.AccountId, read.ModifiedFrom, read.ModifiedBefore, read.ImagesOnly, read.IncludeFolders, read.TermInsideWords).ShouldBe(("a", null, null, null, false, false, false));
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
