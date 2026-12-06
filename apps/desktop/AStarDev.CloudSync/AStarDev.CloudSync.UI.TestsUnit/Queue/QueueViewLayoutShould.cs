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
        var link = Bound("ItemsSource", "DeadLetters").Descendants().Single(element => element.Attribute("Command")?.Value == "{Binding OpenLinkCommand}");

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
    public void show_the_active_transfers_above_the_dead_letters()
    {
        var transfers = View.Descendants().Single(element => element.Name.LocalName == "OperationListView");

        transfers.IsBefore(Bound("IsVisible", "HasDeadLetters")).ShouldBeTrue();
    }

    [Fact]
    public void offer_retry_ignore_and_details_on_each_card_in_that_order()
        => Bound("Command", "DetailsCommand").Parent.ShouldNotBeNull().Elements().Select(button => button.Attribute("Command")?.Value)
            .ShouldBe(["{Binding RetryCommand}", "{Binding IgnoreCommand}", "{Binding DetailsCommand}"]);

    private static XElement Panel => Bound("IsVisible", "HasDeadLetterDetails");

    [Fact]
    public void style_the_details_panel_like_the_operation_details_panel()
    {
        var operations = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Views", "Operations", "Views", "OperationListView.axaml"));

        Panel.Attribute("Classes")?.Value.ShouldBe("details");
        operations.Descendants().ShouldContain(element => (string?)element.Attribute("Classes") == "details");
        Panel.Attribute("DockPanel.Dock")?.Value.ShouldBe("Right");
    }

    [Theory]
    [InlineData("TypeText")]
    [InlineData("FullPath")]
    [InlineData("AccountName")]
    [InlineData("Attempts")]
    [InlineData("DateText")]
    [InlineData("TimeText")]
    [InlineData("OperationId")]
    [InlineData("ItemId")]
    [InlineData("Message")]
    [InlineData("Code")]
    [InlineData("RecordedLink")]
    [InlineData("RecordedText")]
    public void show_each_detail_as_selectable_plain_text(string path)
        => Panel.Descendants().Single(element => element.Attribute("Text")?.Value == $"{{Binding {path}}}").Name.LocalName.ShouldBe("SelectableTextBlock");

    [Fact]
    public void open_the_panels_help_link_only_through_the_checked_command_and_offer_close_but_no_decision()
    {
        var link = Panel.Descendants().Single(element => element.Name.LocalName == "HyperlinkButton");

        link.Attribute("Command")?.Value.ShouldBe("{Binding OpenLinkCommand}");
        link.Attribute("IsVisible")?.Value.ShouldBe("{Binding HasLink}");
        link.Attribute("NavigateUri").ShouldBeNull();
        Panel.Descendants().Where(element => element.Name.LocalName == "Button").ShouldHaveSingleItem().Attribute("Command")?.Value.ShouldBe("{Binding CloseDeadLetterDetailsCommand}");
    }

    [Fact]
    public void show_the_account_in_the_card_header_only_when_there_is_one()
    {
        var account = Bound("Text", "AccountText");

        account.Attribute("IsVisible")?.Value.ShouldBe("{Binding HasAccount}");
        account.Parent.ShouldBe(Bound("Text", "AttemptsText").Parent);
    }
}
