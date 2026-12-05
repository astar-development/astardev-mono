using AStarDev.WallhavenScraper.Localisation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace AStarDev.WallhavenScraper.Settings.Views;

/// <summary>The settings editor. Picks the import and export files here, so the view model only sees paths.</summary>
public partial class SettingsView : UserControl
{
    private static readonly FilePickerFileType[] jsonFiles = [new("JSON") { Patterns = ["*.json"] }];

    /// <summary>Builds the controls declared in <c>SettingsView.axaml</c>.</summary>
    public SettingsView() => InitializeComponent();

    private SettingsViewModel? Settings => DataContext as SettingsViewModel;

    private async void Import(object? sender, RoutedEventArgs eventArgs)
    {
        if (Settings is not { } settings || TopLevel.GetTopLevel(this) is not { } owner) return;

        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = Text(SettingsText.ImportTitle), AllowMultiple = false, FileTypeFilter = jsonFiles });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path) await settings.ImportAsync(path, CancellationToken.None);
    }

    private async void Export(object? sender, RoutedEventArgs eventArgs)
    {
        if (Settings is not { } settings || TopLevel.GetTopLevel(this) is not { } owner) return;

        var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { Title = Text(SettingsText.ExportTitle), SuggestedFileName = "wallhaven-scraper.json", DefaultExtension = "json", FileTypeChoices = jsonFiles });
        if (file?.TryGetLocalPath() is { } path) await settings.ExportAsync(path, CancellationToken.None);
    }

    private static string Text(LocalisationKey key) => LocalisationHost.Service?.Get(key) ?? key.ToString();
}
