using System.Reflection;
using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.CloudSync.UI.Home;
using AStarDev.CloudSync.Web.Components;

namespace AStarDev.CloudSync.TestsArchitecture;

/// <summary>The rules that keep the shared presentation module free of either user interface, and each user interface out of the other and off the daemon's internals.</summary>
public sealed class PresentationArchitectureTestsShouldEnsure
{
    private static readonly string[] BehindTheDaemon =
    [
        "AStarDev.CloudSync.Daemon",
        "AStarDev.CloudSync.Persistence",
        "AStarDev.CloudSync.SyncEngine",
        "AStarDev.CloudSync.Classification",
        "AStarDev.CloudSync.Ports",
        "AStarDev.CloudSync.OneDrive",
        "AStarDev.CloudSync.FakeProvider"
    ];

    private static Assembly Presentation => typeof(ScreenIds).Assembly;

    private static Assembly Web => typeof(ViewModelComponentBase).Assembly;

    private static Assembly Ui => typeof(MainViewModel).Assembly;

    [Fact]
    public void presentation_depends_on_neither_user_interface_nor_anything_behind_the_daemon()
        => ShouldNotDependOn(Presentation, [.. BehindTheDaemon, "Avalonia", "Microsoft.AspNetCore", "AStarDev.CloudSync.UI", "AStarDev.CloudSync.Web"]);

    [Fact]
    public void the_web_ui_depends_on_neither_avalonia_nor_the_avalonia_ui_nor_anything_behind_the_daemon()
        => ShouldNotDependOn(Web, [.. BehindTheDaemon, "Avalonia", "AStarDev.CloudSync.UI"]);

    [Fact]
    public void the_avalonia_ui_depends_on_neither_asp_net_core_nor_the_web_ui()
        => ShouldNotDependOn(Ui, "Microsoft.AspNetCore", "AStarDev.CloudSync.Web");

    private static void ShouldNotDependOn(Assembly assembly, params string[] forbidden)
    {
        var result = Types.InAssembly(assembly).ShouldNot().HaveDependencyOnAny(forbidden).GetResult();

        result.IsSuccessful.ShouldBeTrue($"{assembly.GetName().Name} must not depend on: {string.Join(", ", forbidden)}. Offending: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }
}
