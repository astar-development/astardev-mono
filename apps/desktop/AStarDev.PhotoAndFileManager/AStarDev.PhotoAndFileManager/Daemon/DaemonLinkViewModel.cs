using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Localisation;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AStarDev.PhotoAndFileManager.Daemon;

/// <summary>
/// Shows whether the CloudSync Daemon is reachable: it checks on start and every <see cref="Interval"/>, so starting CloudSync later is picked up without a restart.
/// Each check opens its own connection and closes it again.
/// </summary>
/// <param name="create">Creates a new, unconnected IPC client.</param>
/// <param name="localisation">The status texts.</param>
/// <param name="time">Drives the interval.</param>
/// <param name="post">Runs an action on the UI thread.</param>
internal sealed partial class DaemonLinkViewModel(Func<IIpcClient> create, LocalisationService localisation, TimeProvider time, Action<Action> post) : ObservableObject
{
    /// <summary>How long between checks.</summary>
    public static readonly TimeSpan Interval = DaemonConnection.RetryInterval;

    /// <summary>Whether the Daemon was reachable at the last check.</summary>
    [ObservableProperty]
    public partial DaemonLinkState State { get; private set; } = DaemonLinkState.Connecting;

    /// <summary>The status shown to the user.</summary>
    [ObservableProperty]
    public partial string StatusText { get; private set; } = localisation.Get(PhotoManagerText.Connecting);

    /// <summary>Checks now and then every <see cref="Interval"/> until <paramref name="cancellationToken"/> is cancelled.</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(Interval, time);
        try
        {
            do
            {
                await CheckAsync(cancellationToken);
            }
            while (await timer.WaitForNextTickAsync(cancellationToken));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The app is closing.
        }
    }

    /// <summary>Connects, asks the Daemon whether it is running, closes the connection and shows the outcome.</summary>
    public async Task CheckAsync(CancellationToken cancellationToken)
    {
        var opened = await DaemonConnection.OpenAsync(create, cancellationToken);
        if (opened is Ok<IIpcClient, IpcError> connected) await connected.Value.DisposeAsync();

        var state = opened is Ok<IIpcClient, IpcError> ? DaemonLinkState.Connected : DaemonLinkState.Unavailable;
        var text = localisation.Get(state == DaemonLinkState.Connected ? PhotoManagerText.Connected : PhotoManagerText.Unavailable);
        post(() =>
        {
            State = state;
            StatusText = text;
        });
    }
}
