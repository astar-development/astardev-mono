namespace AStarDev.CloudSync.IPC.TestsUnit.Classification;

public sealed class KeptClassificationMessagesShould
{
    [Fact]
    public void carry_the_requests_across_the_wire()
    {
        var terms = new GetClassificationTerms(500, 100);
        var tags = new ListUserFileTags(new UserFileTagView(Guid.NewGuid(), Guid.NewGuid()), 10);

        IpcJson.FromElement<GetClassificationTerms>(IpcJson.ToElement(terms).ShouldSucceed()).ShouldSucceed().ShouldBe(terms);
        IpcJson.FromElement<ListUserFileTags>(IpcJson.ToElement(tags).ShouldSucceed()).ShouldSucceed().ShouldBe(tags);
    }

    [Fact]
    public void carry_the_answers_across_the_wire_and_never_print_a_term()
    {
        var category = new ClassificationCategoryView(Guid.NewGuid(), "Place");
        var term = new ClassificationTermView(Guid.NewGuid(), "beach", category.Id, "User", true);
        var tag = new UserFileTagView(Guid.NewGuid(), term.Id);

        var terms = IpcJson.FromElement<ClassificationTermsView>(IpcJson.ToElement(new ClassificationTermsView([category], [term], 7)).ShouldSucceed()).ShouldSucceed();
        var tags = IpcJson.FromElement<UserFileTagsView>(IpcJson.ToElement(new UserFileTagsView([tag], true, null)).ShouldSucceed()).ShouldSucceed();

        (terms.Categories.ShouldHaveSingleItem(), terms.Terms.ShouldHaveSingleItem(), terms.Total).ShouldBe((category, term, 7));
        (tags.Tags.ShouldHaveSingleItem(), tags.HasMore, tags.Total).ShouldBe((tag, true, null));
        term.ToString().ShouldNotContain("beach");
    }

    [Fact]
    public void fit_a_full_page_of_tags_in_one_message()
    {
        var page = new UserFileTagsView([.. Enumerable.Range(0, 8000).Select(_ => new UserFileTagView(Guid.NewGuid(), Guid.NewGuid()))], true, long.MaxValue);

        IpcJson.ToElement(page).ShouldSucceed().GetRawText().Length.ShouldBeLessThan(1_000_000);
    }
}
