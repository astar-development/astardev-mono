using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Database;
using AStarDev.WallhavenScraper.Localisation;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace AStarDev.WallhavenScraper.CloudSync;

/// <summary>
/// The link to CloudSync and the photo and file manager while the app runs: on start and every <see cref="Interval"/> it checks the save roots against CloudSync's sync
/// scopes and sends the queued tags to the photo and file manager. Scraping never waits for it, so a closed photo and file manager only delays the tags.
/// </summary>
/// <param name="store">Reads the save roots, so a saved change is checked on the next round.</param>
/// <param name="check">The save root check.</param>
/// <param name="sender">Sends the queued tags.</param>
/// <param name="localisation">The warning texts.</param>
/// <param name="time">Drives the interval.</param>
/// <param name="post">Runs an action on the UI thread.</param>
/// <param name="logger">Records the warning when it changes.</param>
internal sealed partial class CloudSyncViewModel(
    IScraperStore store, SaveRootCheck check, PendingTagSender sender, LocalisationService localisation, TimeProvider time, Action<Action> post, ILogger<CloudSyncViewModel> logger) : ObservableObject
{
    /// <summary>How long between rounds. The photo and file manager knows a new file only after CloudSync has recorded it, so a file sent too early is tried again then.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    /// <summary>How long after the app starts a Daemon that is still starting is shown as starting; after that it is shown as not available.</summary>
    public static readonly TimeSpan StartingGrace = TimeSpan.FromMinutes(5);

    private string lastWarning = string.Empty;
    private DateTimeOffset started;

    /// <summary>Why some wallpapers will get no tags; empty when every save root is inside a sync scope.</summary>
    [ObservableProperty]
    public partial string SaveRootWarning { get; private set; } = string.Empty;

    /// <summary>Runs a round now and then every <see cref="Interval"/> until <paramref name="cancellationToken"/> is cancelled.</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        started = time.GetUtcNow();
        using var timer = new PeriodicTimer(Interval, time);
        try
        {
            do
            {
                await CheckSaveRootsAsync(cancellationToken);
                await sender.SendAsync(cancellationToken);
            }
            while (await timer.WaitForNextTickAsync(cancellationToken));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The app is closing.
        }
    }

    private async Task CheckSaveRootsAsync(CancellationToken cancellationToken)
    {
        if (await store.LoadAsync(cancellationToken) is not Ok<ScraperConfiguration, ScraperError> { Value.Settings: var settings }) return;

        var outside = await check.CheckAsync([settings.BaseDirectory, settings.BaseDirectoryFamous], cancellationToken);
        var warning = outside.Match(
            roots => roots.Count == 0 ? string.Empty : localisation.Format(CloudSyncText.SaveRootsOutside, ("roots", string.Join(", ", roots))),
            error => localisation.Get(UncheckedText(error, time.GetUtcNow() - started)));
        if (warning == lastWarning) return;

        lastWarning = warning;
        switch (outside)
        {
            case Ok<IReadOnlyList<string>, IpcError> { Value.Count: > 0 } found:
                CloudSyncLog.SaveRootsOutside(logger, found.Value.Count);
                break;
            case Fail<IReadOnlyList<string>, IpcError> failed:
                CloudSyncLog.SaveRootsUnchecked(logger, Reason(failed.Error));
                break;
        }

        post(() => SaveRootWarning = warning);
    }

    /// <summary>The warning when the save roots could not be checked: still starting within <see cref="StartingGrace"/> of launch, else not available.</summary>
    /// <param name="error">Why the check failed.</param>
    /// <param name="sinceStart">How long the app has been checking.</param>
    internal static LocalisationKey UncheckedText(IpcError error, TimeSpan sinceStart)
        => error is ConnectionFailed { Reason: var reason } && reason == DaemonConnection.NotRunningReason(DaemonState.Starting) && sinceStart < StartingGrace
            ? CloudSyncText.SaveRootsWaitingForCloudSync
            : CloudSyncText.SaveRootsUnchecked;

    private static string Reason(IpcError error) => error switch
    {
        ConnectionFailed failed => failed.Reason,
        ConnectionLost lost => lost.Reason,
        HandlerFailed refused => refused.Message,
        _ => "The CloudSync daemon could not be reached."
    };
}
