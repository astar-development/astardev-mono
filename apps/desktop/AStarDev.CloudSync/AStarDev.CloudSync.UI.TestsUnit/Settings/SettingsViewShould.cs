using System.Xml.Linq;

namespace AStarDev.CloudSync.UI.TestsUnit.Settings;

public sealed class SettingsViewShould
{
    [Fact]
    public void give_the_theme_dropdown_a_fixed_width_so_selection_does_not_resize_it()
    {
        var view = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Views", "Settings", "Views", "SettingsView.axaml"));

        var dropdown = view.Descendants().Single(element => element.Name.LocalName == "ComboBox" && element.Attribute("ItemsSource")?.Value == "{Binding Themes}");

        dropdown.Attribute("Width").ShouldNotBeNull().Value.ShouldBe("200");
    }
}
