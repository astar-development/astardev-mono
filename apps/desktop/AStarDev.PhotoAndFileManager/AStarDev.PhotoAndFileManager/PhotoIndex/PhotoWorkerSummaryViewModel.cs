using System.ComponentModel;
using AStarDev.PhotoAndFileManager.Localisation;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AStarDev.PhotoAndFileManager.PhotoIndex;

/// <summary>Summarises background photo workers for the main window's status strip.</summary>
internal sealed class PhotoWorkerSummaryViewModel : ObservableObject
{
    private readonly IReadOnlyList<PhotoWorkerViewModel> workers;
    private readonly LocalisationService localisation;

    /// <summary>Tracks the worker states and supplies a compact status.</summary>
    /// <param name="workers">The workers to summarise.</param>
    /// <param name="localisation">The summary text.</param>
    public PhotoWorkerSummaryViewModel(IReadOnlyList<PhotoWorkerViewModel> workers, LocalisationService localisation)
    {
        this.workers = workers;
        this.localisation = localisation;
        foreach (var worker in workers) worker.PropertyChanged += WorkerPropertyChanged;
    }

    /// <summary>The current summary: activity, paused or failed workers, or an up-to-date message.</summary>
    public string StatusText
    {
        get
        {
            var paused = workers.Count(worker => worker.IsPaused);
            var failed = workers.Count(worker => worker.HasFailed);
            if (paused > 0 || failed > 0)
                return localisation.Format(PhotoManagerText.WorkerSummaryAttention, ("paused", paused), ("failed", failed));

            var active = workers.Count(worker => worker.IsActive);

            return active > 0
                ? localisation.Format(PhotoManagerText.WorkerSummaryActive, ("count", active))
                : localisation.Get(PhotoManagerText.WorkerSummaryReady);
        }
    }

    private void WorkerPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(PhotoWorkerViewModel.IsPaused) or nameof(PhotoWorkerViewModel.HasFailed) or nameof(PhotoWorkerViewModel.IsActive))
            OnPropertyChanged(nameof(StatusText));
    }
}
