using Avalonia.Controls;
using Avalonia.Input;

namespace AStarDev.WallhavenScraper.Application;

/// <summary>The scraper's main window: a navigation rail beside the Run, Categories, Tags and Settings pages.</summary>
public partial class MainWindow : Window
{
    /// <summary>Builds the controls declared in <c>MainWindow.axaml</c>.</summary>
    public MainWindow() => InitializeComponent();

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (ToggleThumbnail(Run.ShowThumbnail, e.Key, e.KeyModifiers, e.Source)) e.Handled = true;
    }

    /// <summary>Flips <paramref name="showThumbnail" /> when T (or Shift+T) is pressed outside a text box, so typing "t" still types.</summary>
    /// <returns><see langword="true" /> when the switch was flipped.</returns>
    internal static bool ToggleThumbnail(ToggleSwitch showThumbnail, Key key, KeyModifiers modifiers, object? source)
    {
        if (key != Key.T || (modifiers & ~KeyModifiers.Shift) != KeyModifiers.None || source is TextBox) return false;

        showThumbnail.IsChecked = showThumbnail.IsChecked != true;
        return true;
    }
}
