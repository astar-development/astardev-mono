using System.Diagnostics;
using AStarDev.FunctionalParadigm;

namespace AStarDev.Desktop.Notifications.TestsUnit;

public sealed class NotifySendShould
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static DesktopNotification Sample(NotificationUrgency urgency = NotificationUrgency.Normal) => new("App", "Open", "Title", "Body text", urgency);

    private static ProcessStartInfo Shell(string script)
    {
        var start = new ProcessStartInfo("sh") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add(script);

        return start;
    }

    [Fact]
    public void build_a_notify_send_command_with_title_and_body_as_separate_arguments()
    {
        var start = NotifySend.StartInfo(Sample(NotificationUrgency.Critical));

        start.FileName.ShouldBe("notify-send");
        start.ArgumentList.ShouldBe(["--app-name=App", "--action=default=Open", "--urgency=critical", "Title", "Body text"]);
    }

    [Fact]
    public void ask_for_normal_urgency_for_a_normal_notification()
        => NotifySend.StartInfo(Sample()).ArgumentList.ShouldContain("--urgency=normal");

    [Fact]
    public async Task report_activated_when_the_default_action_is_printed()
    {
        var result = await NotifySend.ShowAsync(Shell("echo default"), TimeSpan.FromSeconds(30), Token);

        result.ShouldBeOfType<Ok<bool, NotifySendError>>().Value.ShouldBeTrue();
    }

    [Fact]
    public async Task report_not_activated_when_the_notification_closes_without_a_click()
    {
        var result = await NotifySend.ShowAsync(Shell("exit 0"), TimeSpan.FromSeconds(30), Token);

        result.ShouldBeOfType<Ok<bool, NotifySendError>>().Value.ShouldBeFalse();
    }

    [Fact]
    public async Task report_failed_with_the_exit_code_when_notify_send_refuses()
    {
        var result = await NotifySend.ShowAsync(Shell("exit 3"), TimeSpan.FromSeconds(30), Token);

        var error = result.ShouldBeOfType<Fail<bool, NotifySendError>>().Error;
        error.Value.ShouldBeOfType<NotifySendFailed>().Reason.ShouldContain("3");
    }

    [Fact]
    public async Task report_unavailable_when_the_program_cannot_start()
    {
        var start = new ProcessStartInfo("astardev-no-such-program") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };

        var result = await NotifySend.ShowAsync(start, TimeSpan.FromSeconds(30), Token);

        result.ShouldBeOfType<Fail<bool, NotifySendError>>().Error.Value.ShouldBeOfType<NotifySendUnavailable>();
    }

    [Fact]
    public async Task throw_cancellation_when_already_cancelled()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => NotifySend.ShowAsync(Sample(), TimeSpan.FromSeconds(10), source.Token));
    }

    [Fact]
    public async Task stop_a_notify_send_that_outlives_its_timeout_and_report_it_unclicked()
    {
        var clock = Stopwatch.StartNew();

        var result = await NotifySend.RunAsync(Shell("sleep 60"), TimeSpan.FromMilliseconds(200), Token);

        result.ShouldBeOfType<Success<(int ExitCode, string Output)>>().Value.ShouldBe((0, string.Empty));
        clock.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task throw_cancellation_and_stop_the_process_when_cancelled_while_notify_send_runs()
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        source.CancelAfter(TimeSpan.FromMilliseconds(200));
        var clock = Stopwatch.StartNew();

        await Should.ThrowAsync<OperationCanceledException>(() => NotifySend.RunAsync(Shell("sleep 60"), TimeSpan.FromSeconds(30), source.Token));

        clock.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(30));
    }
}
