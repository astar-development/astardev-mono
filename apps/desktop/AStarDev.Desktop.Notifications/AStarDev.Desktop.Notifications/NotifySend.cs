using System.Diagnostics;
using AStarDev.FunctionalParadigm;

namespace AStarDev.Desktop.Notifications;

/// <summary>Shows notifications on Linux desktops by running <c>notify-send</c>, which talks to the freedesktop notification service. Clicking a notification prints its default action, which the result reports as activated. A notification not clicked within the click timeout
/// has its process tree killed, which reports as not activated and frees the bus connection it holds. Other platforms report <see cref="NotifySendUnavailable"/>.</summary>
public static class NotifySend
{
    private const string Program = "notify-send";
    private const string ActivateAction = "default";

    /// <summary>Shows <paramref name="notification"/> and waits until it is clicked, closes, or <paramref name="clickTimeout"/> passes.</summary>
    /// <param name="notification">What to show.</param>
    /// <param name="clickTimeout">How long to wait for a click before the notification counts as not clicked.</param>
    /// <param name="cancellationToken">Cancels the wait and kills the process.</param>
    /// <returns><see langword="true"/> when the user clicked the notification, <see langword="false"/> when it closed or timed out unclicked; <see cref="NotifySendUnavailable"/> when <c>notify-send</c> cannot run here,
    /// <see cref="NotifySendFailed"/> when it exits with an error. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public static Task<Result<bool, NotifySendError>> ShowAsync(DesktopNotification notification, TimeSpan clickTimeout, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsLinux()) return Task.FromResult<Result<bool, NotifySendError>>(new Fail<bool, NotifySendError>(new NotifySendUnavailable("Desktop notifications are only supported on Linux.")));

        return ShowAsync(StartInfo(notification), clickTimeout, cancellationToken);
    }

    internal static async Task<Result<bool, NotifySendError>> ShowAsync(ProcessStartInfo start, TimeSpan clickTimeout, CancellationToken cancellationToken)
    {
        var run = await RunAsync(start, clickTimeout, cancellationToken);

        return run.ToResult(exception => (NotifySendError)new NotifySendUnavailable(exception.Message)).Bind(ran => ran.ExitCode == 0
            ? Result.Success<bool, NotifySendError>(ran.Output.Trim() == ActivateAction)
            : Result.Failure<bool, NotifySendError>(new NotifySendFailed($"{start.FileName} exited with code {ran.ExitCode}.")));
    }

    internal static ProcessStartInfo StartInfo(DesktopNotification notification)
    {
        var start = new ProcessStartInfo(Program) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
        start.ArgumentList.Add($"--app-name={notification.AppName}");
        start.ArgumentList.Add($"--action={ActivateAction}={notification.ActionLabel}");
        start.ArgumentList.Add($"--urgency={(notification.Urgency == NotificationUrgency.Critical ? "critical" : "normal")}");
        start.ArgumentList.Add(notification.Title);
        start.ArgumentList.Add(notification.Body);

        return start;
    }

    /// <summary>Runs the process and waits for it to exit, killing it when it outlives <paramref name="timeout"/> or the caller cancels. A process that cannot start is a failure, never a throw.</summary>
    /// <param name="start">The process to run, with standard output redirected.</param>
    /// <param name="timeout">How long the process may run before it is killed. A notification nobody clicks or dismisses never exits on its own.</param>
    /// <param name="cancellationToken">Cancels the wait and kills the process.</param>
    /// <returns>The exit code and standard output, or exit code 0 with empty output when the process was killed at the timeout, which reads as not clicked; a failure carrying the exception when the process cannot start. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    internal static Task<Exceptional<(int ExitCode, string Output)>> RunAsync(ProcessStartInfo start, TimeSpan timeout, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Try.Run(() => Process.Start(start))
            .Bind(Started)
            .BindAsync(process => Try.RunAsync(token => ExchangeAsync(process, timeout, token), cancellationToken));
    }

    private static Exceptional<Process> Started(Process? started)
        => Option.FromNullable(started).Match(process => Exceptional.Success(process), () => Exceptional.Failure<Process>(new InvalidOperationException($"{Program} did not start.")));

    private static async Task<(int ExitCode, string Output)> ExchangeAsync(Process started, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var process = started;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout);
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var exited = process.WaitForExitAsync(cancellationToken);

        var finished = await Task.WhenAny(exited, Task.Delay(Timeout.Infinite, deadline.Token));
        if (finished == exited && exited.IsCompletedSuccessfully) return (process.ExitCode, await output);

        _ = Try.Run(() => KillTree(process));
        cancellationToken.ThrowIfCancellationRequested();

        return (0, string.Empty);
    }

    private static bool KillTree(Process process)
    {
        process.Kill(true);

        return true;
    }
}
