using System.Xml.Linq;

namespace AStarDev.CloudSync.UI.TestsUnit.Queue;

public sealed class QueueViewLayoutShould
{
    private static readonly XDocument View = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Views", "Queue", "Views", "QueueView.axaml"));

    private static XElement Bound(string attribute, string path)
        => View.Descendants().Single(element => element.Attribute(attribute)?.Value == $"{{Binding {path}}}");

    private static bool Scrolls(XElement element) => element.Ancestors().Any(ancestor => ancestor.Name.LocalName == "ScrollViewer");

    [Fact]
    public void scroll_the_dead_letters_and_load_more_within_a_bounded_height()
    {
        var scroller = Bound("ItemsSource", "DeadLetters").Ancestors().Where(ancestor => ancestor.Name.LocalName == "ScrollViewer").ShouldHaveSingleItem();

        scroller.Attribute("MaxHeight").ShouldNotBeNull();
        Scrolls(Bound("Command", "LoadMoreCommand")).ShouldBeTrue();
    }

    [Theory]
    [InlineData("AccountText")]
    [InlineData("PathText")]
    [InlineData("ErrorText")]
    [InlineData("LinkText")]
    public void wrap_long_card_text(string path)
        => Bound("Text", path).Attribute("TextWrapping")?.Value.ShouldBe("Wrap");

    [Fact]
    public void open_the_help_link_with_a_focusable_link_button_that_never_navigates_by_itself()
    {
        var link = Bound("Command", "OpenLinkCommand");

        link.Name.LocalName.ShouldBe("HyperlinkButton");
        link.Attribute("NavigateUri").ShouldBeNull();
        link.Attribute("Focusable").ShouldBeNull();
        link.Attribute("IsVisible")?.Value.ShouldBe("{Binding HasLink}");
    }

    [Theory]
    [InlineData("ItemsSource", "ResolutionChoices")]
    [InlineData("Command", "RequestResolveAllCommand")]
    [InlineData("Command", "ConfirmResolveAllCommand")]
    [InlineData("Command", "CancelResolveAllCommand")]
    public void offer_resolve_all_above_the_list_only_while_there_are_dead_letters(string attribute, string path)
    {
        var control = Bound(attribute, path);

        Scrolls(control).ShouldBeFalse();
        control.Ancestors().ShouldContain(ancestor => (string?)ancestor.Attribute("IsVisible") == "{Binding HasDeadLetters}");
        control.IsBefore(Bound("ItemsSource", "DeadLetters")).ShouldBeTrue();
    }

    [Theory]
    [InlineData("Text", "Title")]
    [InlineData("ItemsSource", "StatusCounts")]
    [InlineData("Text", "ConflictsNote")]
    [InlineData("Text", "DeadLettersHeading")]
    public void keep_the_surrounding_text_out_of_the_scrolling_area(string attribute, string path)
        => Scrolls(Bound(attribute, path)).ShouldBeFalse();

    [Fact]
    public void show_the_account_in_the_card_header_only_when_there_is_one()
    {
        var account = Bound("Text", "AccountText");

        account.Attribute("IsVisible")?.Value.ShouldBe("{Binding HasAccount}");
        account.Parent.ShouldBe(Bound("Text", "AttemptsText").Parent);
    }
}
