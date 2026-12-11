using System.Globalization;
using AStarDev.PhotoManager.Localisation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.PhotoManager.PhotoIndex;

/// <summary>Shows the metadata worker's progress, such as "Reading photo details: 12,500 left", and lets the user pause and resume it.</summary>
internal sealed partial class PhotoMetadataViewModel : ObservableObject
{
    private readonly PhotoMetadataWorker worker;
    private readonly LocalisationService localisation;
    private readonly CultureInfo culture;

    /// <summary>Shows the worker's current progress and follows it from then on.</summary>
    /// <param name="worker">The metadata worker whose progress is shown.</param>
    /// <param name="localisation">The texts.</param>
    /// <param name="culture">Formats the counts.</param>
    /// <param name="post">Runs an action on the UI thread.</param>
    public PhotoMetadataViewModel(PhotoMetadataWorker worker, LocalisationService localisation, CultureInfo culture, Action<Action> post)
    {
        (this.worker, this.localisation, this.culture) = (worker, localisation, culture);
        Show(worker.Status);
        worker.StatusChanged += status => post(() => Show(status));
    }

    /// <summary>The progress shown to the user.</summary>
    [ObservableProperty]
    public partial string StatusText { get; private set; } = string.Empty;

    /// <summary>The pause button's text: "Pause", or "Resume" while paused.</summary>
    [ObservableProperty]
    public partial string ToggleText { get; private set; } = string.Empty;

    /// <summary>Shows <paramref name="status"/>.</summary>
    public void Show(PhotoMetadataStatus status)
    {
        var pending = ("pending", (object?)status.Pending.ToString("N0", culture));
        StatusText = status switch
        {
            { Paused: true } => localisation.Format(PhotoManagerText.MetadataPaused, pending),
            { State: PhotoMetadataState.Reading } => localisation.Format(PhotoManagerText.MetadataReading, pending),
            { State: PhotoMetadataState.Idle } => localisation.Get(PhotoManagerText.MetadataUpToDate),
            { State: PhotoMetadataState.Failed } => localisation.Format(PhotoManagerText.MetadataFailed, ("reason", status.Reason)),
            _ => localisation.Get(PhotoManagerText.MetadataStarting)
        };
        ToggleText = localisation.Get(status.Paused ? PhotoManagerText.MetadataResume : PhotoManagerText.MetadataPause);
    }

    [RelayCommand]
    private void TogglePause()
    {
        if (worker.IsPaused) worker.Resume();
        else worker.Pause();
    }
}
