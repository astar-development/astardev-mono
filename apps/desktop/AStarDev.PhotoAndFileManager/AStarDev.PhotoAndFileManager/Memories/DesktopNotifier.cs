using AStarDev.Desktop.Notifications;
using AStarDev.FunctionalParadigm;

namespace AStarDev.PhotoAndFileManager.Memories;

/// <summary>Shows a desktop notification and waits for a click; tests stand in for it, so they never show one on the desktop.</summary>
internal interface IDesktopNotifier
{
    /// <summary>Shows <paramref name="notification"/> and waits until it is clicked, closes, or <paramref name="clickTimeout"/> passes.</summary>
    /// <param name="notification">What to show, already localised.</param>
    /// <param name="clickTimeout">How long to wait for a click.</param>
    /// <param name="cancellationToken">Cancels the wait and closes the notification; surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns><see langword="true"/> when clicked, <see langword="false"/> when it closed or timed out unclicked; or why it could not be shown.</returns>
    Task<Result<bool, string>> ShowAsync(DesktopNotification notification, TimeSpan clickTimeout, CancellationToken cancellationToken);
}

/// <summary>Shows notifications through <see cref="NotifySend"/>, so on Linux desktops only.</summary>
internal sealed class NotifySendNotifier : IDesktopNotifier
{
    /// <inheritdoc/>
    public async Task<Result<bool, string>> ShowAsync(DesktopNotification notification, TimeSpan clickTimeout, CancellationToken cancellationToken)
        => (await NotifySend.ShowAsync(notification, clickTimeout, cancellationToken)).MapError(error => error switch
        {
            NotifySendUnavailable unavailable => unavailable.Reason,
            NotifySendFailed failed => failed.Reason
        });
}
