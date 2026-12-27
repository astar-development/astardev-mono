using System.Globalization;
using AStarDev.PhotoAndFileManager.Localisation;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AStarDev.PhotoAndFileManager.PhotoIndex;

/// <summary>Shows the photo index's progress, such as "Indexing photos: 312,000 of 498,000", following the sync as it reports.</summary>
internal sealed partial class PhotoIndexViewModel : ObservableObject
{
    private readonly LocalisationService localisation;
    private readonly CultureInfo culture;

    /// <summary>Shows the sync's current progress and follows it from then on.</summary>
    /// <param name="sync">The photo index sync whose progress is shown.</param>
    /// <param name="localisation">The texts.</param>
    /// <param name="culture">Formats the counts.</param>
    /// <param name="post">Runs an action on the UI thread.</param>
    public PhotoIndexViewModel(PhotoIndexSync sync, LocalisationService localisation, CultureInfo culture, Action<Action> post)
    {
        (this.localisation, this.culture) = (localisation, culture);
        Show(sync.Status);
        sync.StatusChanged += status => post(() => Show(status));
    }

    /// <summary>The progress shown to the user.</summary>
    [ObservableProperty]
    public partial string StatusText { get; private set; } = string.Empty;

    /// <summary>Shows <paramref name="status"/>.</summary>
    public void Show(PhotoIndexStatus status)
    {
        var indexed = ("indexed", (object?)status.Indexed.ToString("N0", culture));
        var total = ("total", (object?)status.Total?.ToString("N0", culture));
        StatusText = status switch
        {
            { State: PhotoIndexState.Syncing, Total: not null } => localisation.Format(PhotoManagerText.IndexSyncing, indexed, total),
            { State: PhotoIndexState.Syncing } => localisation.Format(PhotoManagerText.IndexSyncingCount, indexed),
            { State: PhotoIndexState.UpToDate, Total: not null } => localisation.Format(PhotoManagerText.IndexReady, indexed, total),
            { State: PhotoIndexState.UpToDate } => localisation.Format(PhotoManagerText.IndexReadyCount, indexed),
            { State: PhotoIndexState.Unavailable } => localisation.Format(PhotoManagerText.IndexUnavailable, indexed),
            { State: PhotoIndexState.Failed } => localisation.Format(PhotoManagerText.IndexFailed, ("reason", status.Reason)),
            _ => localisation.Get(PhotoManagerText.IndexStarting)
        };
    }
}
