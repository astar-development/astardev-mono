using System.Globalization;
using AStarDev.PhotoAndFileManager.Localisation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.PhotoAndFileManager.PhotoIndex;

/// <summary>The texts one background photo worker's progress is worded with.</summary>
/// <param name="Starting">Before the first run.</param>
/// <param name="Working">While working; takes <c>{pending}</c>.</param>
/// <param name="Paused">While paused; takes <c>{pending}</c>.</param>
/// <param name="UpToDate">When everything is done.</param>
/// <param name="Failed">When the last run failed; takes <c>{reason}</c>.</param>
internal sealed record PhotoWorkerTexts(LocalisationKey Starting, LocalisationKey Working, LocalisationKey Paused, LocalisationKey UpToDate, LocalisationKey Failed)
{
    /// <summary>The metadata worker's texts, such as "Reading photo details: 12,500 left".</summary>
    public static readonly PhotoWorkerTexts Metadata = new(
        PhotoManagerText.MetadataStarting, PhotoManagerText.MetadataReading, PhotoManagerText.MetadataPaused, PhotoManagerText.MetadataUpToDate, PhotoManagerText.MetadataFailed);

    /// <summary>The perceptual hash worker's texts, such as "Fingerprinting photos for similarity: 12,500 left".</summary>
    public static readonly PhotoWorkerTexts PerceptualHashes = new(
        PhotoManagerText.HashStarting, PhotoManagerText.HashWorking, PhotoManagerText.HashPaused, PhotoManagerText.HashUpToDate, PhotoManagerText.HashFailed);

    /// <summary>The CLIP embedding worker's texts, such as "Looking at what photos show: 12,500 left".</summary>
    public static readonly PhotoWorkerTexts ClipEmbeddings = new(
        PhotoManagerText.ClipStarting, PhotoManagerText.ClipWorking, PhotoManagerText.ClipPaused, PhotoManagerText.ClipUpToDate, PhotoManagerText.ClipFailed);

    /// <summary>The face worker's texts, such as "Finding faces: 12,500 left".</summary>
    public static readonly PhotoWorkerTexts Faces = new(
        PhotoManagerText.FaceStarting, PhotoManagerText.FaceWorking, PhotoManagerText.FacePaused, PhotoManagerText.FaceUpToDate, PhotoManagerText.FaceFailed);

    /// <summary>The video worker's texts, such as "Reading video details: 120 left".</summary>
    public static readonly PhotoWorkerTexts Videos = new(
        PhotoManagerText.VideoStarting, PhotoManagerText.VideoWorking, PhotoManagerText.VideoPaused, PhotoManagerText.VideoUpToDate, PhotoManagerText.VideoFailed);

    /// <summary>The photo quality worker's texts, such as "Scoring blur and exposure: 12,500 left".</summary>
    public static readonly PhotoWorkerTexts Quality = new(
        PhotoManagerText.QualityStarting, PhotoManagerText.QualityWorking, PhotoManagerText.QualityPaused, PhotoManagerText.QualityUpToDate, PhotoManagerText.QualityFailed);
}

/// <summary>Shows one background photo worker's progress, such as "Reading photo details: 12,500 left", and lets the user pause and resume it.</summary>
internal sealed partial class PhotoWorkerViewModel : ObservableObject
{
    private readonly PhotoStageWorker worker;
    private readonly PhotoWorkerTexts texts;
    private readonly LocalisationService localisation;
    private readonly CultureInfo culture;

    /// <summary>Shows the worker's current progress and follows it from then on.</summary>
    /// <param name="worker">The worker whose progress is shown.</param>
    /// <param name="texts">The texts its progress is worded with.</param>
    /// <param name="localisation">The texts.</param>
    /// <param name="culture">Formats the counts.</param>
    /// <param name="post">Runs an action on the UI thread.</param>
    public PhotoWorkerViewModel(PhotoStageWorker worker, PhotoWorkerTexts texts, LocalisationService localisation, CultureInfo culture, Action<Action> post)
    {
        (this.worker, this.texts, this.localisation, this.culture) = (worker, texts, localisation, culture);
        Show(worker.Status);
        worker.StatusChanged += status => post(() => Show(status));
    }

    /// <summary>The progress shown to the user.</summary>
    [ObservableProperty]
    public partial string StatusText { get; private set; } = string.Empty;

    /// <summary>The pause button's text: "Pause", or "Resume" while paused.</summary>
    [ObservableProperty]
    public partial string ToggleText { get; private set; } = string.Empty;

    /// <summary>Whether the worker is paused.</summary>
    [ObservableProperty]
    public partial bool IsPaused { get; private set; }

    /// <summary>Whether the worker's last run failed.</summary>
    [ObservableProperty]
    public partial bool HasFailed { get; private set; }

    /// <summary>Whether the worker is starting or processing work.</summary>
    [ObservableProperty]
    public partial bool IsActive { get; private set; }

    /// <summary>Shows <paramref name="status"/>.</summary>
    public void Show(PhotoWorkerStatus status)
    {
        IsPaused = status.Paused;
        HasFailed = status.State == PhotoWorkerState.Failed;
        IsActive = status.State is PhotoWorkerState.Starting or PhotoWorkerState.Preparing or PhotoWorkerState.Working;
        var pending = ("pending", (object?)status.Pending.ToString("N0", culture));
        StatusText = status switch
        {
            { Paused: true } => localisation.Format(texts.Paused, pending),
            { State: PhotoWorkerState.Preparing } => localisation.Get(PhotoManagerText.WorkerPreparing),
            { State: PhotoWorkerState.Working } => localisation.Format(texts.Working, pending),
            { State: PhotoWorkerState.Idle } => localisation.Get(texts.UpToDate),
            { State: PhotoWorkerState.Failed } => localisation.Format(texts.Failed, ("reason", status.Reason)),
            _ => localisation.Get(texts.Starting)
        };
        ToggleText = localisation.Get(status.Paused ? PhotoManagerText.WorkerResume : PhotoManagerText.WorkerPause);
    }

    [RelayCommand]
    private void TogglePause()
    {
        if (worker.IsPaused) worker.Resume();
        else worker.Pause();
    }
}
