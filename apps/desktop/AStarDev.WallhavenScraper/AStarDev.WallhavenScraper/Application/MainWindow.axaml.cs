using Avalonia.Controls;

namespace AStarDev.WallhavenScraper.Application;

/// <summary>The scraper's only window; for now it holds the settings editor.</summary>
public partial class MainWindow : Window
{
    /// <summary>Builds the controls declared in <c>MainWindow.axaml</c>.</summary>
    public MainWindow() => InitializeComponent();
}
