using AStarDev.WallhavenScraper.CloudSync;
using AStarDev.WallhavenScraper.Localisation;
using AStarDev.WallhavenScraper.Scraping;
using AStarDev.WallhavenScraper.Settings;
using AStarDev.WallhavenScraper.TagFlags;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AStarDev.WallhavenScraper.Application;

/// <summary>
/// What the main window shows: a navigation rail of Run, Categories, Tags and Settings, with Run selected on start, and the page of the selected entry.
/// Showing the Tags page reloads the tag flag editor, so it lists the tags stored by scrapes since it was last shown and drops unsaved edits.
/// </summary>
internal sealed partial class MainWindowViewModel : ObservableObject
{
    /// <summary>Creates the rail over the pages' view models.</summary>
    /// <param name="scrape">Run, Cancel and the run's status.</param>
    /// <param name="settings">The settings editor, shared by the Run pills and the Categories and Settings pages.</param>
    /// <param name="tagFlags">The tag flag editor shown on the Tags page.</param>
    /// <param name="cloudSync">The save root warning.</param>
    /// <param name="localisation">The rail entries' titles.</param>
    /// <param name="preferences">The gallery tile width.</param>
    public MainWindowViewModel(ScrapeViewModel scrape, SettingsViewModel settings, TagFlagEditorViewModel tagFlags, CloudSyncViewModel cloudSync, LocalisationService localisation, UiPreferences preferences)
    {
        Preferences = preferences;
        Scrape = scrape;
        Settings = settings;
        TagFlags = tagFlags;
        CloudSync = cloudSync;
        Destinations =
        [
            new(NavigationPage.Run, "▶️", localisation.Get(NavigationText.Run)),
            new(NavigationPage.Categories, "🗂️", localisation.Get(NavigationText.Categories)),
            new(NavigationPage.Tags, "🏷️", localisation.Get(NavigationText.Tags)),
            new(NavigationPage.Settings, "⚙️", localisation.Get(NavigationText.Settings))
        ];
        SelectedDestination = Destinations[0];
    }

    /// <summary>Run, Cancel and the run's status.</summary>
    public ScrapeViewModel Scrape { get; }

    /// <summary>The settings editor.</summary>
    public SettingsViewModel Settings { get; }

    /// <summary>The tag flag editor.</summary>
    public TagFlagEditorViewModel TagFlags { get; }

    /// <summary>The save root warning.</summary>
    public CloudSyncViewModel CloudSync { get; }

    /// <summary>The gallery tile width, remembered between runs of the app.</summary>
    public UiPreferences Preferences { get; }

    /// <summary>The rail's entries, in order.</summary>
    public IReadOnlyList<NavigationDestination> Destinations { get; }

    /// <summary>The rail entry whose page is shown.</summary>
    [ObservableProperty]
    public partial NavigationDestination? SelectedDestination { get; set; }

    partial void OnSelectedDestinationChanged(NavigationDestination? value)
    {
        // The editor reports a failed load in its status, so nothing is lost by not awaiting it.
        if (value?.Page == NavigationPage.Tags) _ = TagFlags.LoadAsync(CancellationToken.None);
    }
}
