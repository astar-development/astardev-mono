using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Localisation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.PhotoAndFileManager.Classification.Screen;

/// <summary>The reclassify control of the Classifications screen: starts a run and shows how far it has got, also for the run the app starts by itself.</summary>
internal sealed partial class ClassificationReclassifyViewModel : ObservableObject
{
    private readonly Reclassifier reclassifier;
    private readonly ClassificationStore store;
    private readonly LocalisationService localisation;
    private readonly CultureInfo culture;
    private int runsSeen;

    /// <summary>Follows the runs of <paramref name="reclassifier"/>.</summary>
    /// <param name="reclassifier">Reclassifies every file.</param>
    /// <param name="store">Knows when the last run finished.</param>
    /// <param name="localisation">The texts.</param>
    /// <param name="culture">Formats the count and the date.</param>
    /// <param name="post">Runs an action on the UI thread.</param>
    public ClassificationReclassifyViewModel(Reclassifier reclassifier, ClassificationStore store, LocalisationService localisation, CultureInfo culture, Action<Action> post)
    {
        this.reclassifier = reclassifier;
        this.store = store;
        this.localisation = localisation;
        this.culture = culture;
        runsSeen = reclassifier.RunsEnded;
        reclassifier.Changed += () => post(Show);
        Show();
    }

    /// <summary>Raised when a run ends, however it ended.</summary>
    public event Action? Finished;

    /// <summary>Whether a run is active.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    public partial bool IsRunning { get; private set; }

    /// <summary>How far the run has got, that the last one stopped early, or when one last finished; empty until <see cref="LoadStatusCommand"/> has run.</summary>
    [ObservableProperty]
    public partial string StatusText { get; private set; } = string.Empty;

    private bool CanStart => !IsRunning;

    /// <summary>Reclassifies every file. Unavailable while a run is active.</summary>
    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task StartAsync(CancellationToken cancellationToken)
    {
        // Classifying blocks the thread it runs on.
        if (await Task.Run(() => reclassifier.RunAsync(cancellationToken), cancellationToken) == ReclassifyOutcome.AlreadyRunning) StatusText = localisation.Get(ClassificationsText.ReclassifyAlreadyRunning);
    }

    /// <summary>Shows the active run, or how and when the last one ended.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task LoadStatusAsync()
    {
        var last = await Task.Run(() => store.LastReclassifyAsync(CancellationToken.None));
        if (reclassifier.IsRunning) return;

        StatusText = reclassifier.LastOutcome == ReclassifyOutcome.Failed
            ? localisation.Get(ClassificationsText.ReclassifyFailed)
            : last.Match(
                run => run.Match(
                    finished => localisation.Format(ClassificationsText.ReclassifyDone, ("date", finished.CompletedUtc.ToLocalTime().ToString("g", culture))),
                    () => localisation.Get(ClassificationsText.ReclassifyNever)),
                localisation.Describe);
    }

    private void Show()
    {
        IsRunning = reclassifier.IsRunning;
        if (IsRunning) StatusText = localisation.Format(ClassificationsText.ReclassifyRunning, ("count", reclassifier.FilesDone.ToString("N0", culture)));
        if (IsRunning || runsSeen == reclassifier.RunsEnded) return;

        runsSeen = reclassifier.RunsEnded;
        LoadStatusCommand.Execute(null);
        Finished?.Invoke();
    }
}
