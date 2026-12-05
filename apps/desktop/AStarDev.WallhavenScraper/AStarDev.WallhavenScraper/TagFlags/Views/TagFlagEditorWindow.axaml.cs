using Avalonia.Controls;

namespace AStarDev.WallhavenScraper.TagFlags.Views;

/// <summary>The tag flag editor window, opened from the main window's Edit Tags button.</summary>
public partial class TagFlagEditorWindow : Window
{
    /// <summary>Builds the controls declared in <c>TagFlagEditorWindow.axaml</c>.</summary>
    public TagFlagEditorWindow() => InitializeComponent();
}
