namespace AStarDev.Desktop.Notifications;

/// <summary>This platform has no <c>notify-send</c>, or it could not start.</summary>
/// <param name="Reason">What is missing, for the log.</param>
public sealed record NotifySendUnavailable(string Reason);

/// <summary><c>notify-send</c> ran and refused the notification.</summary>
/// <param name="Reason">Why, for the log.</param>
public sealed record NotifySendFailed(string Reason);

/// <summary>Everything that can go wrong showing a notification through <c>notify-send</c>, as values. Match it exhaustively.</summary>
public union NotifySendError(NotifySendUnavailable, NotifySendFailed);
