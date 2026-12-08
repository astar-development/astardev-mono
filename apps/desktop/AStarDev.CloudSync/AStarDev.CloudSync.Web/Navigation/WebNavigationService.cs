using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.FunctionalParadigm;
using Microsoft.AspNetCore.Components;

namespace AStarDev.CloudSync.Web.Navigation;

/// <summary>Navigates by changing the browser address, so the back button, bookmarks and new tabs work. One per circuit.</summary>
/// <param name="registered">The circuit's screens. Navigating to a screen not among them fails, as in the Avalonia UI.</param>
/// <param name="navigation">The circuit's navigation manager.</param>
internal sealed class WebNavigationService(IEnumerable<IScreen> registered, NavigationManager navigation) : INavigationService
{
    private readonly Dictionary<ScreenId, IScreen> screens = registered.ToDictionary(screen => screen.Id);

    /// <inheritdoc/>
    public event EventHandler? Navigated;

    /// <inheritdoc/>
    /// <remarks>The screen of the browser's current address, or the Dashboard when the address is no registered screen's. Needs a registered Dashboard, as the Avalonia UI does.</remarks>
    public IScreen Current => ScreenRoutes.ScreenOf(navigation.ToBaseRelativePath(navigation.Uri)) is { } shown && screens.TryGetValue(shown, out var screen) ? screen : screens[ScreenId.Dashboard];

    /// <inheritdoc/>
    public string? CurrentTargetId { get; private set; }

    /// <inheritdoc/>
    public Result<Unit, NavigationError> Navigate(ScreenId screen, string? targetId = null)
    {
        if (!screens.TryGetValue(screen, out var destination)) return new Fail<Unit, NavigationError>(new ScreenNotRegistered(screen));

        CurrentTargetId = string.IsNullOrWhiteSpace(targetId) ? null : targetId;
        navigation.NavigateTo(ScreenRoutes.RouteOf(screen, CurrentTargetId));
        destination.OnNavigatedTo(CurrentTargetId);
        Navigated?.Invoke(this, EventArgs.Empty);

        return new Ok<Unit, NavigationError>(Unit.Instance);
    }
}
