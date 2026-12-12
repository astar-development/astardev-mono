using AStarDev.FunctionalParadigm;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;

namespace AStarDev.Desktop.Theming;

/// <summary>
/// Makes one theme's resource dictionaries the running application's colours and sets the light or dark variant to match.
/// <see cref="ThemeCatalogue.System"/> follows the desktop: it sets <see cref="ThemeVariant.Default"/> and swaps between the catalogue's light and dark themes as the desktop changes.
/// </summary>
/// <param name="catalogue">The themes the app offers.</param>
public sealed class ThemeSwitcher(ThemeCatalogue catalogue)
{
    private readonly List<ResourceInclude> applied = [];
    private Avalonia.Application? following;

    /// <summary>The theme applied last, or <see langword="null"/> until <see cref="Apply"/> succeeds.</summary>
    public string? Current { get; private set; }

    /// <summary>The names of the themes that can be applied, <see cref="ThemeCatalogue.System"/> first.</summary>
    public IReadOnlyList<string> Available => catalogue.Names;

    /// <summary>Applies a theme. Controls bound with <c>DynamicResource</c> pick the change up. Safe to call again to switch themes.</summary>
    /// <param name="themeName">One of <see cref="Available"/>.</param>
    /// <returns><see cref="Unit"/>; or why not, leaving the current theme untouched.</returns>
    public Result<Unit, ThemeSwitchError> Apply(string themeName)
    {
        if (Avalonia.Application.Current is not { } application) return new Fail<Unit, ThemeSwitchError>(new ThemeSwitchNoApplication());

        if (themeName == ThemeCatalogue.System)
        {
            application.RequestedThemeVariant = ThemeVariant.Default;
            Follow(application);
            Merge(application, Named(application.ActualThemeVariant == ThemeVariant.Dark ? catalogue.SystemDark : catalogue.SystemLight));
        }
        else
        {
            if (Named(themeName) is not { } theme) return new Fail<Unit, ThemeSwitchError>(new ThemeSwitchUnknownTheme(themeName));

            Merge(application, theme);
            application.RequestedThemeVariant = theme.Variant;
        }

        Current = themeName;

        return new Ok<Unit, ThemeSwitchError>(Unit.Instance);
    }

    private ThemeChoice? Named(string name) => catalogue.Themes.FirstOrDefault(theme => theme.Name == name);

    private void Follow(Avalonia.Application application)
    {
        if (ReferenceEquals(following, application)) return;

        following = application;
        application.ActualThemeVariantChanged += (_, _) =>
        {
            if (Current == ThemeCatalogue.System) Merge(application, Named(application.ActualThemeVariant == ThemeVariant.Dark ? catalogue.SystemDark : catalogue.SystemLight));
        };
    }

    private void Merge(Avalonia.Application application, ThemeChoice? theme)
    {
        var includes = theme is null || catalogue.Root is not { } root ? [] : catalogue.FilesOf(theme).Select(path => new ResourceInclude(root) { Source = new Uri(root, $"{path}.axaml") }).ToList();
        foreach (var previous in applied) _ = application.Resources.MergedDictionaries.Remove(previous);
        applied.Clear();
        foreach (var include in includes) application.Resources.MergedDictionaries.Add(include);
        applied.AddRange(includes);
    }
}
