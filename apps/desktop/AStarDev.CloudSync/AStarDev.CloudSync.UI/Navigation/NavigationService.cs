using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.UI.Navigation;

/// <summary>Keeps the registered screens by id and which one is current.</summary>
internal sealed class NavigationService : INavigationService
{
    private readonly Dictionary<ScreenId, IScreen> screens;

    /// <summary>Indexes the screens, lands on the Dashboard and tells every other screen it is hidden.</summary>
    /// <param name="registered">Every registered screen. Must include a Dashboard and no duplicate ids; composition tests guard this.</param>
    public NavigationService(IEnumerable<IScreen> registered)
    {
        screens = registered.ToDictionary(screen => screen.Id);
        Current = screens[ScreenId.Dashboard];
        foreach (var screen in screens.Values.Where(screen => screen != Current)) screen.OnShownChanged(false);
    }

    /// <inheritdoc/>
    public event EventHandler? Navigated;

    /// <inheritdoc/>
    public IScreen Current { get; private set; }

    /// <inheritdoc/>
    public string? CurrentTargetId { get; private set; }

    /// <inheritdoc/>
    public Result<Unit, NavigationError> Navigate(ScreenId screen, string? targetId = null)
    {
        if (!screens.TryGetValue(screen, out var destination)) return new Fail<Unit, NavigationError>(new ScreenNotRegistered(screen));

        if (destination != Current)
        {
            Current.OnShownChanged(false);
            destination.OnShownChanged(true);
        }

        Current = destination;
        CurrentTargetId = string.IsNullOrWhiteSpace(targetId) ? null : targetId;
        destination.OnNavigatedTo(CurrentTargetId);
        Navigated?.Invoke(this, EventArgs.Empty);

        return new Ok<Unit, NavigationError>(Unit.Instance);
    }
}
