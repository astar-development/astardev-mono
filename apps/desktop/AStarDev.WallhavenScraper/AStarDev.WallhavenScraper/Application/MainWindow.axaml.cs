using AStarDev.WallhavenScraper.TagFlags.Views;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace AStarDev.WallhavenScraper.Application;

/// <summary>The scraper's main window: the run controls above the settings editor.</summary>
public partial class MainWindow : Window
{
    /// <summary>Builds the controls declared in <c>MainWindow.axaml</c>.</summary>
    public MainWindow() => InitializeComponent();

    private async void EditTags(object? sender, RoutedEventArgs eventArgs)
    {
        if (DataContext is not MainWindowViewModel { TagFlags: var editor }) return;

        // Reload on every open, so the editor shows the tags stored by scrapes since it was last open and drops unsaved edits.
        await editor.LoadAsync(CancellationToken.None);
        await new TagFlagEditorWindow { DataContext = editor }.ShowDialog(this);
    }
}
