using AStarDev.WallhavenScraper.Application;
using Avalonia.Controls;
using Avalonia.Input;

namespace AStarDev.WallhavenScraper.TestsUnit.Application;

public sealed class MainWindowShortcutShould
{
    [Theory]
    [InlineData(KeyModifiers.None)]
    [InlineData(KeyModifiers.Shift)]
    public void HideThenShowTheGalleryWhenTIsPressedOutsideATextBox(KeyModifiers modifiers)
    {
        var showGallery = new ToggleSwitch { IsChecked = true };

        MainWindow.ToggleGallery(showGallery, Key.T, modifiers, new Button()).ShouldBeTrue();
        showGallery.IsChecked.ShouldBe(false);

        MainWindow.ToggleGallery(showGallery, Key.T, modifiers, new Button()).ShouldBeTrue();
        showGallery.IsChecked.ShouldBe(true);
    }

    [Fact]
    public void LeaveTheGalleryAloneWhenTIsTypedInATextBox()
    {
        var showGallery = new ToggleSwitch { IsChecked = true };

        MainWindow.ToggleGallery(showGallery, Key.T, KeyModifiers.None, new TextBox()).ShouldBeFalse();
        showGallery.IsChecked.ShouldBe(true);
    }

    [Theory]
    [InlineData(Key.R, KeyModifiers.None)]
    [InlineData(Key.T, KeyModifiers.Control)]
    public void IgnoreOtherKeys(Key key, KeyModifiers modifiers)
    {
        var showGallery = new ToggleSwitch { IsChecked = true };

        MainWindow.ToggleGallery(showGallery, key, modifiers, new Button()).ShouldBeFalse();
        showGallery.IsChecked.ShouldBe(true);
    }
}
