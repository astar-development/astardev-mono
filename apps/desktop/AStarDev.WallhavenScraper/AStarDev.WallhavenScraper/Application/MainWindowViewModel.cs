using AStarDev.WallhavenScraper.CloudSync;
using AStarDev.WallhavenScraper.Scraping;
using AStarDev.WallhavenScraper.Settings;
using AStarDev.WallhavenScraper.TagFlags;

namespace AStarDev.WallhavenScraper.Application;

/// <summary>What the main window shows: the scrape controls above the settings editor.</summary>
/// <param name="Scrape">Run, Cancel and the run's status.</param>
/// <param name="Settings">The settings editor.</param>
/// <param name="TagFlags">The tag flag editor, opened in its own window.</param>
/// <param name="CloudSync">The save root warning.</param>
internal sealed record MainWindowViewModel(ScrapeViewModel Scrape, SettingsViewModel Settings, TagFlagEditorViewModel TagFlags, CloudSyncViewModel CloudSync);
