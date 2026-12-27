using AStarDev.PhotoAndFileManager.Tray;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Tray;

public sealed class TrayLifecycleShould
{
    private readonly RecordingHost host = new();

    [Fact]
    public void cancel_a_user_close_and_hide_the_window()
    {
        var lifecycle = new TrayLifecycle(host);

        lifecycle.HandleWindowClosing().ShouldBeTrue();

        host.Calls.ShouldBe(["Hide"]);
    }

    [Fact]
    public void let_the_close_through_once_quit_was_chosen()
    {
        var lifecycle = new TrayLifecycle(host);
        lifecycle.Quit();

        lifecycle.HandleWindowClosing().ShouldBeFalse();

        host.Calls.ShouldBe(["Exit"]);
    }

    [Fact]
    public void show_the_window_on_show()
    {
        new TrayLifecycle(host).Show();

        host.Calls.ShouldBe(["Show"]);
    }

    [Fact]
    public void request_application_exit_on_quit()
    {
        new TrayLifecycle(host).Quit();

        host.Calls.ShouldBe(["Exit"]);
    }

    private sealed class RecordingHost : ITrayHost
    {
        public List<string> Calls { get; } = [];

        public void Show() => Calls.Add("Show");

        public void Hide() => Calls.Add("Hide");

        public void Exit() => Calls.Add("Exit");
    }
}
