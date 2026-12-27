using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Localisation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.PhotoAndFileManager.Schedule;

/// <summary>Installs and removes a job's systemd user timer from the settings, so the job runs while the photo and file manager is closed, and shows whether it is installed.</summary>
/// <param name="installer">Writes the units and runs <c>systemctl --user</c>.</param>
/// <param name="job">The job.</param>
/// <param name="timer">The timer unit for the settings in force.</param>
/// <param name="localisation">The texts.</param>
internal sealed partial class ScheduleViewModel(ScheduleInstaller installer, ScheduledJob job, Func<string> timer, LocalisationService localisation) : ObservableObject
{
    /// <summary>Whether the job's timer is installed.</summary>
    [ObservableProperty]
    public partial bool IsInstalled { get; private set; } = installer.IsInstalled(job);

    /// <summary>Why the schedule could not be installed, updated or removed; empty otherwise.</summary>
    [ObservableProperty]
    public partial string MessageText { get; private set; } = string.Empty;

    /// <summary>Rewrites the timer for the settings in force when it is installed; called when the job's setting changes.</summary>
    public async Task UpdateAsync(CancellationToken cancellationToken) => Show(await installer.UpdateAsync(job, timer(), cancellationToken));

    [RelayCommand]
    private async Task InstallAsync(CancellationToken cancellationToken) => Show(await installer.InstallAsync(job, timer(), cancellationToken));

    [RelayCommand]
    private async Task RemoveAsync(CancellationToken cancellationToken) => Show(await installer.RemoveAsync(job, cancellationToken));

    private void Show(Result<Unit, string> changed)
    {
        IsInstalled = installer.IsInstalled(job);
        MessageText = changed.Match(_ => string.Empty, reason => localisation.Format(PhotoManagerText.ScheduleFailed, ("reason", reason)));
    }
}
