using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;

internal sealed class FakeNavigationService : INavigationService
{
    public List<ScreenId> Visited { get; } = [];

    public IScreen Current => throw new NotSupportedException();

    public string? CurrentTargetId => null;

    public event EventHandler? Navigated
    {
        add { }
        remove { }
    }

    public Result<Unit, NavigationError> Navigate(ScreenId screen, string? targetId = null)
    {
        Visited.Add(screen);

        return new Ok<Unit, NavigationError>(Unit.Instance);
    }
}
