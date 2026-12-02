using System.ComponentModel;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.UI.Localisation;
using CommunityToolkit.Mvvm.ComponentModel;
using AStarDev.CloudSync.UI.Presentation;

namespace AStarDev.CloudSync.UI.Connection;

/// <summary>The line under the starting up title: each startup step the daemon reports, held for at least <see cref="MinimumDisplay"/> so fast steps can still be read.</summary>
internal sealed partial class StartupMessagesViewModel : ViewModelBase, IDisposable
{
    private readonly ConnectionViewModel connection;
    private readonly ILocalisationService localisation;
    private readonly Queue<string> pending = [];
    private readonly ITimer timer;
    private bool finished;

    /// <summary>Follows <paramref name="connection"/> until it first connects to a daemon that has finished starting.</summary>
    /// <param name="connection">The daemon link whose reported startup steps are shown.</param>
    /// <param name="localisation">Turns each step into text.</param>
    /// <param name="time">Times how long each message is held.</param>
    /// <param name="post">Runs the timer's callback on the UI thread. Omit to run it inline.</param>
    public StartupMessagesViewModel(ConnectionViewModel connection, ILocalisationService localisation, TimeProvider time, Action<Action>? post = null)
    {
        this.connection = connection;
        this.localisation = localisation;
        var postToUi = post ?? (action => action());
        timer = time.CreateTimer(_ => postToUi(ShowNext), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        Message = localisation.Get(StartupText.Waiting);
        connection.PropertyChanged += Follow;
    }

    /// <summary>The shortest time a message is shown before the next one replaces it.</summary>
    public static TimeSpan MinimumDisplay { get; } = TimeSpan.FromMilliseconds(200);

    /// <summary>The message shown now: waiting for the daemon until it reports a step, then each step in turn, then a last connected message.</summary>
    [ObservableProperty]
    public partial string Message { get; set; }

    /// <summary>True while a message is still within its <see cref="MinimumDisplay"/> or others wait behind it, so the starting up screen stays up until the last one has been seen.</summary>
    [ObservableProperty]
    public partial bool IsHolding { get; set; }

    /// <summary>Stops the hold timer. Safe to call twice.</summary>
    public void Dispose() => timer.Dispose();

    private void Follow(object? sender, PropertyChangedEventArgs args)
    {
        if (finished) return;

        if (args.PropertyName == nameof(ConnectionViewModel.DaemonStatus) && connection.DaemonStatus is { State: DaemonState.Starting } status) Show(TextOf(status));
        if (args.PropertyName != nameof(ConnectionViewModel.HasConnected) || !connection.HasConnected) return;

        finished = true;
        connection.PropertyChanged -= Follow;
        Show(localisation.Get(StartupText.Connected));
    }

    private string TextOf(DaemonStatusView status)
        => status.Detail is { } detail ? localisation.Format(LocalisationKey.From($"Startup.Step.{status.Step}"), ("detail", detail)) : localisation.Get(LocalisationKey.From($"Startup.Step.{status.Step}"));

    private void Show(string message)
    {
        if (IsHolding) pending.Enqueue(message);
        else Hold(message);
    }

    private void Hold(string message)
    {
        Message = message;
        IsHolding = true;
        timer.Change(MinimumDisplay, Timeout.InfiniteTimeSpan);
    }

    private void ShowNext()
    {
        if (pending.TryDequeue(out var message)) Hold(message);
        else IsHolding = false;
    }
}
