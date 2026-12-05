using AStarDev.WallhavenScraper.Scraping;
using AStarDev.WallhavenScraper.Settings;

namespace AStarDev.WallhavenScraper.Application;

/// <summary>What the main window shows: the scrape controls above the settings editor.</summary>
/// <param name="Scrape">Run, Cancel and the run's status.</param>
/// <param name="Settings">The settings editor.</param>
internal sealed record MainWindowViewModel(ScrapeViewModel Scrape, SettingsViewModel Settings);
