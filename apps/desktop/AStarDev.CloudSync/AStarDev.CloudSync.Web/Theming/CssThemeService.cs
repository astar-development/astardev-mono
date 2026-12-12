using AStarDev.CloudSync.Presentation.Theming;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Web.Theming;

/// <summary>Switches the page's colours by naming a CSS class, <c>theme-{name in lower case}</c>, that the layout puts on its root element. One per circuit.</summary>
internal sealed class CssThemeService : IThemeService
{
    /// <summary>Raised after <see cref="Apply"/> changes the theme, so the layout re-renders with the new class.</summary>
    public event EventHandler? Changed;

    /// <inheritdoc />
    public string? Current { get; private set; }

    /// <inheritdoc />
    /// <remarks>The themes <c>wwwroot/app.css</c> styles; the same names as the Avalonia UI's themes.</remarks>
    public IReadOnlyList<string> Available { get; } = ["System", "Dark", "Hacker", "Light", "PurpleUnicorn"];

    /// <summary>The CSS class for <see cref="Current"/>, or for Dark until a theme is applied.</summary>
    public string CssClass => $"theme-{(Current ?? "Dark").ToLowerInvariant()}";

    /// <inheritdoc />
    public Result<Unit, ThemeError> Apply(string themeName)
    {
        var known = Available.FirstOrDefault(theme => string.Equals(theme, themeName, StringComparison.OrdinalIgnoreCase));
        if (known is null) return new Fail<Unit, ThemeError>(new UnknownTheme(themeName));

        Current = known;
        Changed?.Invoke(this, EventArgs.Empty);

        return new Ok<Unit, ThemeError>(Unit.Instance);
    }
}
