using AStarDev.CloudSync.Presentation.Theming;
using AStarDev.FunctionalParadigm;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;

namespace AStarDev.CloudSync.UI.Theming;

/// <summary>Merges the resource dictionaries of a theme into the running application.</summary>
internal sealed class ThemeService : IThemeService
{
    private const string Root = "avares://AStarDev.CloudSync.UI/Themes/";

    private static readonly string[] shared = ["Icons"];

    private static readonly string[] features = ["Common", "Conflicts", "Navigation", "Onboarding", "Providers", "Settings"];

    private static readonly Dictionary<string, ThemeVariant> themes = new()
    {
        ["Dark"] = ThemeVariant.Dark,
        ["Light"] = ThemeVariant.Light,
        ["Hacker"] = ThemeVariant.Dark,
        ["Purple Unicorn"] = ThemeVariant.Dark
    };

    private readonly List<ResourceInclude> applied = [];

    /// <inheritdoc/>
    public string? Current { get; private set; }

    /// <inheritdoc/>
    public IReadOnlyList<string> Available => [.. themes.Keys];

    /// <inheritdoc/>
    public Result<Unit, ThemeError> Apply(string themeName)
    {
        if (Avalonia.Application.Current is not { } application) return new Fail<Unit, ThemeError>(new NoApplication());

        if (!themes.TryGetValue(themeName, out var variant)) return new Fail<Unit, ThemeError>(new UnknownTheme(themeName));

        var includes = Files(themeName).Select(Include).ToList();
        foreach (var previous in applied) application.Resources.MergedDictionaries.Remove(previous);
        applied.Clear();
        foreach (var include in includes) application.Resources.MergedDictionaries.Add(include);
        applied.AddRange(includes);
        application.RequestedThemeVariant = variant;
        Current = themeName;

        return new Ok<Unit, ThemeError>(Unit.Instance);
    }

    internal static IEnumerable<string> Files(string themeName) => features.Select(file => $"{themeName.Replace(" ", "")}/{file}").Concat(shared.Select(file => $"Shared/{file}"));

    private static ResourceInclude Include(string path) => new(new Uri(Root)) { Source = new Uri($"{Root}{path}.axaml") };
}
