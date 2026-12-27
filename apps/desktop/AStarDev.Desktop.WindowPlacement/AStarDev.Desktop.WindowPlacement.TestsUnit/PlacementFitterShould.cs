using Avalonia;

namespace AStarDev.Desktop.WindowPlacement.TestsUnit;

public sealed class PlacementFitterShould
{
    private static readonly Monitor Primary = new("DP-1", new(0, 0, 1920, 1080), 1, true);
    private static readonly Monitor Second = new("HDMI-1", new(1920, 0, 2560, 1440), 1, false);
    private static readonly SavedPlacement OnSecond = new("HDMI-1", 100, 50, 1000, 700, false);

    [Fact]
    public void put_the_window_back_on_its_monitor() => Fit(OnSecond, Primary, Second).ShouldBe(new(new(2020, 50), new(1000, 700)));

    [Fact]
    public void follow_the_monitor_when_the_layout_changes()
        => Fit(OnSecond, Primary, Second with { Bounds = new(-2560, 200, 2560, 1440) })
            .ShouldBe(new(new(-2460, 250), new(1000, 700)));

    [Fact]
    public void keep_a_window_that_hangs_over_an_edge_but_can_still_be_dragged()
        => Fit(OnSecond with { X = -900, Y = 1300 }, Primary, Second).ShouldBe(new(new(1020, 1300), new(1000, 700)));

    [Fact]
    public void centre_the_window_on_the_primary_monitor_when_its_own_is_missing()
        => Fit(OnSecond, Primary).ShouldBe(new(new(460, 174), new(1000, 700)));

    [Theory]
    [InlineData(5000, 50)]
    [InlineData(100, 1430)]
    [InlineData(100, -200)]
    [InlineData(2500, 50)]
    public void centre_the_window_on_the_primary_monitor_when_its_title_bar_is_out_of_reach(int x, int y)
        => Fit(OnSecond with { X = x, Y = y }, Primary, Second).ShouldBe(new(new(460, 174), new(1000, 700)));

    [Fact]
    public void shrink_a_window_that_does_not_fit_the_primary_monitor()
        => Fit(OnSecond with { Width = 2400, Height = 1300 }, Primary).ShouldBe(new(new(56, 56), new(1808, 936)));

    [Fact]
    public void work_in_the_primary_monitors_own_scale()
        => Fit(OnSecond with { Width = 1200 }, Primary with { Bounds = new(0, 0, 3840, 2160), Scaling = 2 })
            .ShouldBe(new(new(720, 348), new(1200, 700)));

    [Fact]
    public void keep_a_maximised_window_on_its_monitor_even_when_its_normal_position_no_longer_fits()
        => Fit(OnSecond with { X = 5000, IsMaximised = true }, Primary, Second).ShouldBe(new(new(2700, 354), new(1000, 700)));

    [Fact]
    public void use_the_first_monitor_when_none_is_primary() => Fit(OnSecond, Primary with { IsPrimary = false }).ShouldBe(new(new(460, 174), new(1000, 700)));

    [Fact]
    public void place_nothing_without_monitors() => Fit(OnSecond).ShouldBeNull();

    private static FittedPlacement? Fit(SavedPlacement saved, params Monitor[] monitors) => PlacementFitter.Fit(saved, monitors);
}
