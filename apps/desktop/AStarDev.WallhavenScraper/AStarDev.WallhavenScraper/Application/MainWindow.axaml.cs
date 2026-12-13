using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;

namespace AStarDev.WallhavenScraper.Application;

/// <summary>The scraper's main window: a navigation rail beside the Run, Categories, Tags and Settings pages, over the latest wallpaper blurred.</summary>
public partial class MainWindow : Window
{
    /// <summary>Builds the controls declared in <c>MainWindow.axaml</c>.</summary>
    public MainWindow()
    {
        InitializeComponent();
        Backdrop[!IsVisibleProperty] = Run.ShowGallery[!ToggleButton.IsCheckedProperty];
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (ToggleGallery(Run.ShowGallery, e.Key, e.KeyModifiers, e.Source)) e.Handled = true;
    }

    /// <summary>Flips <paramref name="showGallery" /> when T (or Shift+T) is pressed outside a text box, so typing "t" still types.</summary>
    /// <returns><see langword="true" /> when the switch was flipped.</returns>
    internal static bool ToggleGallery(ToggleSwitch showGallery, Key key, KeyModifiers modifiers, object? source)
    {
        if (key != Key.T || (modifiers & ~KeyModifiers.Shift) != KeyModifiers.None || source is TextBox) return false;

        showGallery.IsChecked = showGallery.IsChecked != true;
        return true;
    }
}
