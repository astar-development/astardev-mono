using AStarDev.CloudSync.UI.Tray;

namespace AStarDev.CloudSync.UI.TestsUnit.Tray;

public sealed class TrayStartShould
{
    [Theory]
    [InlineData(new[] { "--tray" }, true)]
    [InlineData(new[] { "--other", "--tray" }, true)]
    [InlineData(new string[0], false)]
    [InlineData(new[] { "tray" }, false)]
    public void start_hidden_in_the_tray_only_when_asked(string[] args, bool hidden)
        => TrayStart.Hidden(args).ShouldBe(hidden);
}
