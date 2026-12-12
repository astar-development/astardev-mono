using AStarDev.CloudSync.Presentation.Theming;
using AStarDev.Desktop.Theming;
using AStarDev.FunctionalParadigm;
using Avalonia.Styling;

namespace AStarDev.CloudSync.UI.Theming;

/// <summary>CloudSync's themes, applied by the shared <see cref="ThemeSwitcher"/>: System, then Dark, Light, Hacker and Purple Unicorn.</summary>
internal sealed class ThemeService : IThemeService
{
    /// <summary>CloudSync's theme folders and the dictionaries each holds.</summary>
    public static readonly ThemeCatalogue Catalogue = new(
        new Uri("avares://AStarDev.CloudSync.UI/Themes/"),
        ["Common", "Conflicts", "Navigation", "Onboarding", "Providers", "Settings"],
        ["Icons"],
        [
            new("Dark", "Dark", ThemeVariant.Dark),
            new("Light", "Light", ThemeVariant.Light),
            new("Hacker", "Hacker", ThemeVariant.Dark),
            new("Purple Unicorn", "PurpleUnicorn", ThemeVariant.Dark)
        ]);

    private readonly ThemeSwitcher switcher = new(Catalogue);

    /// <inheritdoc/>
    public string? Current => switcher.Current;

    /// <inheritdoc/>
    public IReadOnlyList<string> Available => switcher.Available;

    /// <inheritdoc/>
    public Result<Unit, ThemeError> Apply(string themeName)
        => switcher.Apply(themeName).Match(
            Result.Success<Unit, ThemeError>,
            error => Result.Failure<Unit, ThemeError>(error is ThemeSwitchUnknownTheme unknown ? new UnknownTheme(unknown.Theme) : new NoApplication()));

    internal static IEnumerable<string> Files(string themeName) => Catalogue.FilesOf(Catalogue.Themes.Single(theme => theme.Name == themeName));
}
