using System.Globalization;
using System.Xml.Linq;

namespace AStarDev.CloudSync.UI.TestsUnit.Classifications;

public sealed class ClassificationsViewShould
{
    // The Fluent scroll bar overlays the content, so the margin must exceed its expanded width to leave a visible gap.
    private const double ExpandedScrollBarWidth = 16;

    [Fact]
    public void keep_the_suggestion_rows_clear_of_the_expanded_scroll_bar()
    {
        var view = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Views", "Classifications", "Views", "ClassificationsView.axaml"));

        var rows = view.Descendants().Single(element => element.Name.LocalName == "ItemsControl" && (string?)element.Attribute("ItemsSource") == "{Binding Rows}");
        var margin = ((string?)rows.Attribute("Margin"))?.Split(',') ?? ["0", "0", "0", "0"];

        double.Parse(margin[2], CultureInfo.InvariantCulture).ShouldBeGreaterThan(ExpandedScrollBarWidth);
    }
}
