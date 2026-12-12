using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.Ai;
using AStarDev.PhotoManager.Dashboard;
using AStarDev.PhotoManager.Localisation;
using AStarDev.PhotoManager.Tags;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AStarDev.PhotoManager.Settings;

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

/// <summary>The settings page: the AI models with their size, licence and download progress, and the AI tag threshold.</summary>
internal sealed partial class SettingsViewModel : ObservableObject
{
    private readonly TagSettings tags;
    private readonly LocalisationService localisation;
    private bool loaded;

    /// <summary>Lists every model in <see cref="AiModels.All"/> and follows their downloads from then on.</summary>
    /// <param name="store">Downloads and keeps the models.</param>
    /// <param name="tags">Keeps the AI tag threshold.</param>
    /// <param name="localisation">The texts.</param>
    /// <param name="culture">Formats sizes and percentages.</param>
    /// <param name="post">Runs an action on the UI thread.</param>
    public SettingsViewModel(ModelStore store, TagSettings tags, LocalisationService localisation, CultureInfo culture, Action<Action> post)
    {
        (this.tags, this.localisation) = (tags, localisation);
        Models = [.. AiModels.All.Select(model => new ModelRowViewModel(model, store.Received(model), localisation, culture))];
        store.Progress += download => post(() => Models.FirstOrDefault(row => row.Model == download.Model)?.Show(download, culture));
    }

    /// <summary>The AI models, in the order of <see cref="AiModels.All"/>.</summary>
    public IReadOnlyList<ModelRowViewModel> Models { get; }

    /// <summary>The similarity an AI tag must reach to be sent to CloudSync; saved as it changes. Decimal for the number box.</summary>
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

    /// <summary>Shows the saved threshold; changes are saved from then on.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        TagThreshold = Math.Round((decimal)await tags.ThresholdAsync(cancellationToken), 2);
        loaded = true;
    }

    partial void OnTagThresholdChanged(decimal? value)
    {
        if (!loaded || value is not { } threshold) return;

        var previous = Saving;
        Saving = SaveAsync(previous, (float)threshold);
    }

    private async Task SaveAsync(Task previous, float threshold)
    {
        await previous;
        MessageText = (await tags.SaveThresholdAsync(threshold, CancellationToken.None)).Match(_ => string.Empty, reason => localisation.Format(PhotoManagerText.TagThresholdFailed, ("reason", reason)));
    }
}
