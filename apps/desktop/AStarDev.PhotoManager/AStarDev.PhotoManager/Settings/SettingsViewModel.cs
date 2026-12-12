using System.Globalization;
using AStarDev.PhotoManager.Ai;
using AStarDev.PhotoManager.Dashboard;
using AStarDev.PhotoManager.Localisation;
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

/// <summary>The settings page: the AI models with their size, licence and download progress.</summary>
internal sealed class SettingsViewModel
{
    /// <summary>Lists every model in <see cref="AiModels.All"/> and follows their downloads from then on.</summary>
    /// <param name="store">Downloads and keeps the models.</param>
    /// <param name="localisation">The texts.</param>
    /// <param name="culture">Formats sizes and percentages.</param>
    /// <param name="post">Runs an action on the UI thread.</param>
    public SettingsViewModel(ModelStore store, LocalisationService localisation, CultureInfo culture, Action<Action> post)
    {
        Models = [.. AiModels.All.Select(model => new ModelRowViewModel(model, store.Received(model), localisation, culture))];
        store.Progress += download => post(() => Models.FirstOrDefault(row => row.Model == download.Model)?.Show(download, culture));
    }

    /// <summary>The AI models, in the order of <see cref="AiModels.All"/>.</summary>
    public IReadOnlyList<ModelRowViewModel> Models { get; }
}
