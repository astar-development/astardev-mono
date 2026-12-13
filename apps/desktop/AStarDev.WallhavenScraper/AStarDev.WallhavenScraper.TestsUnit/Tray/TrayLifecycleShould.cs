using AStarDev.WallhavenScraper.Tray;

namespace AStarDev.WallhavenScraper.TestsUnit.Tray;

public sealed class TrayLifecycleShould
{
    private readonly List<string> calls = [];

    private TrayLifecycle CreateLifecycle() => new(() => calls.Add("hide"), () => calls.Add("show"), () => calls.Add("exit"));

    [Fact]
    public void CancelAUserCloseAndHideTheWindow()
    {
        var lifecycle = CreateLifecycle();

        lifecycle.HandleWindowClosing().ShouldBeTrue();
        calls.ShouldBe(["hide"]);
    }

    [Fact]
    public void LetTheCloseThroughOnceQuitWasChosen()
    {
        var lifecycle = CreateLifecycle();

        lifecycle.Quit();

        lifecycle.HandleWindowClosing().ShouldBeFalse();
        calls.ShouldBe(["exit"]);
    }

    [Fact]
    public void ShowTheWindowWhenShowIsChosen()
    {
        CreateLifecycle().Show();

        calls.ShouldBe(["show"]);
    }

    [Fact]
    public void RequestApplicationExitWhenQuitIsChosen()
    {
        CreateLifecycle().Quit();

        calls.ShouldBe(["exit"]);
    }
}
