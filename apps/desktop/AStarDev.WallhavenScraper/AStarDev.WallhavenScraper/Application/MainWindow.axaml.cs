using Avalonia.Controls;

namespace AStarDev.WallhavenScraper.Application;

/// <summary>The scraper's only window: the Categories run controls above the settings editor.</summary>
public partial class MainWindow : Window
{
    /// <summary>Builds the controls declared in <c>MainWindow.axaml</c>.</summary>
    public MainWindow() => InitializeComponent();
}
