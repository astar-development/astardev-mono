using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.Schedule;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.PhotoAndFileManager.Memories;

/// <summary>
/// The daily memories notification's settings, switched on or off and the time, and its in-app check: while the app is open, <see cref="RunAsync"/> asks
/// <see cref="MemoriesNotifier.NotifyAsync"/> once a minute, which shows the day's notification once, at or after the chosen time. A click raises <see cref="Clicked"/>.
/// The <see cref="Schedule"/> notifies while the app is closed; the day notified is claimed in the photo index, so the two never both notify.
/// </summary>
/// <param name="notifier">Notifies the day's memories and keeps the settings.</param>
/// <param name="installer">Installs the systemd user timer.</param>
/// <param name="time">Times the checks.</param>
/// <param name="localisation">The texts.</param>
internal sealed partial class MemoriesNotificationViewModel(MemoriesNotifier notifier, ScheduleInstaller installer, TimeProvider time, LocalisationService localisation) : ObservableObject
{
    /// <summary>How often <see cref="RunAsync"/> checks whether the time has come.</summary>
    public static readonly TimeSpan Tick = TimeSpan.FromMinutes(1);

    private bool loaded;

    /// <summary>Raised on the caller's thread when the notification is clicked, so the window can show the memories.</summary>
    public event EventHandler? Clicked;

    /// <summary>The systemd user timer that notifies while the app is closed, rewritten when the time changes.</summary>
    public ScheduleViewModel Schedule => field ??= new ScheduleViewModel(installer, ScheduledJob.Memories, () => ScheduleUnits.MemoriesTimer(At()), localisation);

    /// <summary>Whether the notification is shown each day; saved as it changes.</summary>
    [ObservableProperty]
    public partial bool IsEnabled { get; set; } = MemoriesNotificationSettings.Default.Enabled;

    /// <summary>The local time of day it is shown from; saved as it changes. A <see cref="TimeSpan"/> for the time picker.</summary>
    [ObservableProperty]
    public partial TimeSpan? NotifyAt { get; set; } = MemoriesNotificationSettings.Default.Time.ToTimeSpan();

    /// <summary>Why the settings could not be loaded or saved; empty otherwise.</summary>
    [ObservableProperty]
    public partial string MessageText { get; private set; } = string.Empty;

    /// <summary>The settings being saved, one after another; done once the last change is saved.</summary>
    public Task Saving { get; private set; } = Task.CompletedTask;

    /// <summary>Loads the settings, then checks at once and every <see cref="Tick"/> until <paramref name="cancellationToken"/> is cancelled.</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            await LoadAsync(cancellationToken);
            await CheckAsync(cancellationToken);
            using var timer = new PeriodicTimer(Tick, time);
            while (await timer.WaitForNextTickAsync(cancellationToken)) await CheckAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The app is closing.
        }
    }

    /// <summary>Shows today's notification if it is due, and raises <see cref="Clicked"/> when it is clicked. Failures are logged by the notifier.</summary>
    public async Task CheckAsync(CancellationToken cancellationToken)
    {
        if (await notifier.NotifyAsync(cancellationToken) is Ok<MemoriesNotificationOutcome, string> { Value: MemoriesNotificationOutcome.Clicked }) Clicked?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        _ = (await notifier.SettingsAsync(cancellationToken)).Tap(saved => (IsEnabled, NotifyAt) = (saved.Enabled, saved.Time.ToTimeSpan()), Failed);
        loaded = true;
    }

    partial void OnIsEnabledChanged(bool value) => Save();

    partial void OnNotifyAtChanged(TimeSpan? value) => Save();

    private void Save()
    {
        if (!loaded) return;

        var (previous, settings) = (Saving, new MemoriesNotificationSettings(IsEnabled, At()));
        Saving = SaveAsync(previous, settings);
    }

    private async Task SaveAsync(Task previous, MemoriesNotificationSettings settings)
    {
        await previous;
        MessageText = (await notifier.SaveSettingsAsync(settings, CancellationToken.None)).Match(_ => string.Empty, reason => Describe(reason));
        await Schedule.UpdateAsync(CancellationToken.None);
    }

    private TimeOnly At()
    {
        var at = NotifyAt ?? MemoriesNotificationSettings.Default.Time.ToTimeSpan();

        return new TimeOnly(at.Hours, at.Minutes);
    }

    private void Failed(string reason) => MessageText = Describe(reason);

    private string Describe(string reason) => localisation.Format(PhotoManagerText.MemoriesNotificationFailed, ("reason", reason));
}
