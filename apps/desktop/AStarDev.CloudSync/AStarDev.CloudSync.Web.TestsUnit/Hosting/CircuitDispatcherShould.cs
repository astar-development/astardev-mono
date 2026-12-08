using AStarDev.CloudSync.Web.Hosting;

namespace AStarDev.CloudSync.Web.TestsUnit.Hosting;

public sealed class CircuitDispatcherShould
{
    private static Func<Action, Task> Inline(List<string> through) => action =>
    {
        through.Add("invoked");
        action();

        return Task.CompletedTask;
    };

    [Fact]
    public void hold_work_posted_before_the_layout_attaches_and_run_it_in_order_on_attach()
    {
        var dispatcher = new CircuitDispatcher();
        var ran = new List<string>();
        var through = new List<string>();
        dispatcher.Post(() => ran.Add("first"));
        dispatcher.Post(() => ran.Add("second"));

        ran.ShouldBeEmpty();
        dispatcher.Attach(Inline(through));

        ran.ShouldBe(["first", "second"]);
        through.Count.ShouldBe(2);
    }

    [Fact]
    public void run_work_through_the_attached_renderer()
    {
        var dispatcher = new CircuitDispatcher();
        var through = new List<string>();
        var ran = false;
        dispatcher.Attach(Inline(through));

        dispatcher.Post(() => ran = true);

        ran.ShouldBeTrue();
        through.ShouldBe(["invoked"]);
    }
}
