using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Ai;
using AStarDev.Desktop.Theming;
using AStarDev.PhotoAndFileManager.Dashboard;
using AStarDev.PhotoAndFileManager.Events;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.Tags;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AStarDev.PhotoAndFileManager.Settings;

/// <summary>One AI model on the settings page: its name, size, licence and whether it is downloaded.</summary>
internal sealed partial class ModelRowViewModel : ObservableObject
{
    private readonly LocalisationService localisation;

    /// <summary>Shows <paramref name="model"/> with <paramref name="received"/> bytes on disk.</summary>
    /// <param name="model">The model.</param>
    /// <param name="received">How many bytes are on disk.</param>
    /// <param name="localisation">The texts.</param>
    /// <param name="culture">Formats the size.</param>
    public ModelRowViewModel(AiModel model, long received, LocalisationService localisation, CultureInfo culture)
    {
        (Model, this.localisation) = (model, localisation);
        Size = ByteSize.Format(model.Size, culture);
        Show(new ModelDownload(model, received), culture);
    }

    /// <summary>The model.</summary>
    public AiModel Model { get; }

    /// <summary>What it is.</summary>
    public string Name => Model.Name;

    /// <summary>Its size, such as "85 MB".</summary>
    public string Size { get; }

    /// <summary>Its licence.</summary>
    public string Licence => Model.Licence;

    /// <summary>"Downloaded", "Not downloaded yet", "Downloading: 45%", or why the download failed.</summary>
    [ObservableProperty]
    public partial string Status { get; private set; } = string.Empty;

    /// <summary>Shows how far <paramref name="download"/> has got.</summary>
    public void Show(ModelDownload download, CultureInfo culture)
        => Status = download switch
        {
            { Complete: true } => localisation.Get(PhotoManagerText.AiModelDownloaded),
            { Failure: { } failure } => localisation.Format(PhotoManagerText.AiModelFailed, ("reason", failure)),
            { Received: 0 } => localisation.Get(PhotoManagerText.AiModelNotDownloaded),
            _ => localisation.Format(PhotoManagerText.AiModelDownloading, ("percent", ((double)download.Received / Model.Size).ToString("P0", culture)))
        };
}

/// <summary>A theme to choose from.</summary>
/// <param name="Name">The theme's name, as saved and applied.</param>
/// <param name="Display">Its name in the user's language.</param>
internal sealed record ThemeOption(string Name, string Display);

/// <summary>The settings page: the AI models with their size, licence and download progress, and the AI tag threshold.</summary>
internal sealed partial class SettingsViewModel : ObservableObject
{
    private readonly TagSettings tags;
    private readonly ThemeSettings themeSettings;
    private readonly Action<string> applyTheme;
    private readonly HomeSettings home;
    private readonly LocalisationService localisation;
    private readonly CultureInfo culture;
    private bool loaded;

    /// <summary>Lists every model in <see cref="AiModels.All"/> and follows their downloads from then on.</summary>
    /// <param name="store">Downloads and keeps the models.</param>
    /// <param name="tags">Keeps the AI tag threshold.</param>
    /// <param name="themeSettings">Keeps the chosen theme.</param>
    /// <param name="applyTheme">Applies a theme to the running app.</param>
    /// <param name="home">Keeps where home is, for trips.</param>
    /// <param name="localisation">The texts.</param>
    /// <param name="culture">Formats sizes and percentages.</param>
    /// <param name="post">Runs an action on the UI thread.</param>
    public SettingsViewModel(ModelStore store, TagSettings tags, ThemeSettings themeSettings, Action<string> applyTheme, HomeSettings home, LocalisationService localisation, CultureInfo culture,
        Action<Action> post)
    {
        (this.tags, this.themeSettings, this.applyTheme, this.home, this.localisation, this.culture) = (tags, themeSettings, applyTheme, home, localisation, culture);
        Themes = [.. ThemeCatalogue.LightAndDark.Names.Select(name => new ThemeOption(name, localisation.Get(ThemeText(name))))];
        SelectedTheme = Themes[0];
        Models = [.. AiModels.All.Select(model => new ModelRowViewModel(model, store.Received(model), localisation, culture))];
        store.Progress += download => post(() => Models.FirstOrDefault(row => row.Model == download.Model)?.Show(download, culture));
    }

    /// <summary>The AI models, in the order of <see cref="AiModels.All"/>.</summary>
    public IReadOnlyList<ModelRowViewModel> Models { get; }

    /// <summary>The similarity an AI tag must reach to be put on the photo; saved as it changes. Decimal for the number box.</summary>
    [ObservableProperty]
    public partial decimal? TagThreshold { get; set; } = Math.Round((decimal)TagSettings.DefaultThreshold, 2);

    /// <summary>The lowest threshold the number box allows.</summary>
    public decimal MinimumTagThreshold => (decimal)TagSettings.MinimumThreshold;

    /// <summary>The highest threshold the number box allows.</summary>
    public decimal MaximumTagThreshold => (decimal)TagSettings.MaximumThreshold;

    /// <summary>Why the threshold could not be saved; empty otherwise.</summary>
    [ObservableProperty]
    public partial string MessageText { get; private set; } = string.Empty;

    /// <summary>The threshold being saved; done once the last change is saved.</summary>
    public Task Saving { get; private set; } = Task.CompletedTask;

    /// <summary>The themes to choose from: System, Light and Dark.</summary>
    public IReadOnlyList<ThemeOption> Themes { get; }

    /// <summary>The theme chosen; applied at once and saved, so the next run starts with it.</summary>
    [ObservableProperty]
    public partial ThemeOption SelectedTheme { get; set; }

    /// <summary>Home's latitude, for trips; none while home is proposed from the library.</summary>
    [ObservableProperty]
    public partial decimal? HomeLatitude { get; set; }

    /// <summary>Home's longitude, for trips; none while home is proposed from the library.</summary>
    [ObservableProperty]
    public partial decimal? HomeLongitude { get; set; }

    /// <summary>Where home is proposed from the library, used while none is set; empty when no photo records a location.</summary>
    [ObservableProperty]
    public partial string ProposedHomeText { get; private set; } = string.Empty;

    /// <summary>Shows the saved threshold; changes are saved from then on.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        _ = (await home.HomeAsync(cancellationToken)).Tap(set => (HomeLatitude, HomeLongitude) = ((decimal)Math.Round(set.Latitude, 4), (decimal)Math.Round(set.Longitude, 4)));
        ShowProposed(await home.ProposeAsync(cancellationToken));
        TagThreshold = Math.Round((decimal)await tags.ThresholdAsync(cancellationToken), 2);
        var saved = themeSettings.Theme();
        SelectedTheme = Themes.FirstOrDefault(theme => theme.Name == saved) ?? Themes[0];
        loaded = true;
    }

    /// <summary>Saves home as typed; trips are worked out again.</summary>
    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private async Task SaveHomeAsync(CancellationToken cancellationToken)
    {
        if (HomeLatitude is not { } latitude || HomeLongitude is not { } longitude) return;

        MessageText = (await home.SaveAsync(new GeoPoint((double)latitude, (double)longitude), cancellationToken))
            .Match(_ => string.Empty, reason => localisation.Format(PhotoManagerText.HomeSaveFailed, ("reason", reason)));
    }

    /// <summary>Clears home, so the proposed one is used.</summary>
    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private async Task ClearHomeAsync(CancellationToken cancellationToken)
    {
        (HomeLatitude, HomeLongitude) = (null, null);
        MessageText = (await home.SaveAsync(null, cancellationToken)).Match(_ => string.Empty, reason => localisation.Format(PhotoManagerText.HomeSaveFailed, ("reason", reason)));
    }

    private void ShowProposed(Option<GeoPoint> proposed)
        => ProposedHomeText = proposed.Match(
            point => localisation.Format(PhotoManagerText.HomeProposed, ("latitude", point.Latitude.ToString("F4", culture)), ("longitude", point.Longitude.ToString("F4", culture))),
            () => string.Empty);

    partial void OnTagThresholdChanged(decimal? value)
    {
        if (!loaded || value is not { } threshold) return;

        var previous = Saving;
        Saving = SaveAsync(previous, (float)threshold);
    }

    partial void OnSelectedThemeChanged(ThemeOption value)
    {
        if (!loaded) return;

        applyTheme(value.Name);
        var previous = Saving;
        Saving = SaveThemeAsync(previous, value.Name);
    }

    private static LocalisationKey ThemeText(string name) => name switch
    {
        "Light" => PhotoManagerText.ThemeLight,
        "Dark" => PhotoManagerText.ThemeDark,
        _ => PhotoManagerText.ThemeSystem
    };

    private async Task SaveThemeAsync(Task previous, string theme)
    {
        await previous;
        MessageText = (await themeSettings.SaveAsync(theme, CancellationToken.None)).Match(_ => string.Empty, reason => localisation.Format(PhotoManagerText.ThemeSaveFailed, ("reason", reason)));
    }

    private async Task SaveAsync(Task previous, float threshold)
    {
        await previous;
        MessageText = (await tags.SaveThresholdAsync(threshold, CancellationToken.None)).Match(_ => string.Empty, reason => localisation.Format(PhotoManagerText.TagThresholdFailed, ("reason", reason)));
    }
}
