using AStarDev.WallhavenScraper.Application;
using Avalonia.Controls;
using Avalonia.Input;

namespace AStarDev.WallhavenScraper.TestsUnit.Application;

public sealed class MainWindowShortcutShould
{
    [Theory]
    [InlineData(KeyModifiers.None)]
    [InlineData(KeyModifiers.Shift)]
    public void HideThenShowTheThumbnailWhenTIsPressedOutsideATextBox(KeyModifiers modifiers)
    {
        var showThumbnail = new ToggleSwitch { IsChecked = true };

        MainWindow.ToggleThumbnail(showThumbnail, Key.T, modifiers, new Button()).ShouldBeTrue();
        showThumbnail.IsChecked.ShouldBe(false);

        MainWindow.ToggleThumbnail(showThumbnail, Key.T, modifiers, new Button()).ShouldBeTrue();
        showThumbnail.IsChecked.ShouldBe(true);
    }

    [Fact]
    public void LeaveTheThumbnailAloneWhenTIsTypedInATextBox()
    {
        var showThumbnail = new ToggleSwitch { IsChecked = true };

        MainWindow.ToggleThumbnail(showThumbnail, Key.T, KeyModifiers.None, new TextBox()).ShouldBeFalse();
        showThumbnail.IsChecked.ShouldBe(true);
    }

    [Theory]
    [InlineData(Key.R, KeyModifiers.None)]
    [InlineData(Key.T, KeyModifiers.Control)]
    public void IgnoreOtherKeys(Key key, KeyModifiers modifiers)
    {
        var showThumbnail = new ToggleSwitch { IsChecked = true };

        MainWindow.ToggleThumbnail(showThumbnail, key, modifiers, new Button()).ShouldBeFalse();
        showThumbnail.IsChecked.ShouldBe(true);
    }
}
