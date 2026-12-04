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
}
