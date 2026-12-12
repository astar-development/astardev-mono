using Avalonia.Styling;

namespace AStarDev.Desktop.Theming;

/// <summary>One theme an app offers.</summary>
/// <param name="Name">The name shown and saved, such as <c>Purple Unicorn</c>.</param>
/// <param name="Folder">The folder under <see cref="ThemeCatalogue.Root"/> that holds its dictionaries, such as <c>PurpleUnicorn</c>.</param>
/// <param name="Variant">Whether Avalonia's own controls draw light or dark under it.</param>
public sealed record ThemeChoice(string Name, string Folder, ThemeVariant Variant);

/// <summary>
/// The themes an app offers and where their dictionaries are: each theme merges <c>&lt;Root&gt;&lt;Folder&gt;/&lt;file&gt;.axaml</c> for every one of <see cref="Files"/>,
/// then <c>&lt;Root&gt;Shared/&lt;file&gt;.axaml</c> for every one of <see cref="SharedFiles"/>.
/// An app with no dictionaries of its own gives no files, and its themes only set the light or dark variant.
/// </summary>
/// <param name="Root">The <c>avares://</c> folder holding the theme folders, ending in a slash; none when the app has no dictionaries.</param>
/// <param name="Files">The dictionary files every theme folder holds, without the extension.</param>
/// <param name="SharedFiles">The dictionary files of the <c>Shared</c> folder, merged under every theme.</param>
/// <param name="Themes">The themes, in the order they are offered; <see cref="System"/> is offered before them.</param>
/// <param name="SystemLight">The theme <see cref="System"/> uses while the desktop is light.</param>
/// <param name="SystemDark">The theme <see cref="System"/> uses while the desktop is dark.</param>
public sealed record ThemeCatalogue(
    Uri? Root,
    IReadOnlyList<string> Files,
    IReadOnlyList<string> SharedFiles,
    IReadOnlyList<ThemeChoice> Themes,
    string SystemLight = "Light",
    string SystemDark = "Dark")
{
    /// <summary>The theme that follows the desktop's light or dark setting as it changes.</summary>
    public const string System = "System";

    /// <summary>The usual Light and Dark themes with no dictionaries: Avalonia's own controls in the desktop's variant.</summary>
    public static readonly ThemeCatalogue LightAndDark = new(null, [], [], [new("Light", "Light", ThemeVariant.Light), new("Dark", "Dark", ThemeVariant.Dark)]);

    /// <summary>Every theme name that can be applied, <see cref="System"/> first.</summary>
    public IReadOnlyList<string> Names => [System, .. Themes.Select(theme => theme.Name)];

    /// <summary>The dictionary paths, relative to <see cref="Root"/>, that the theme merges.</summary>
    /// <param name="theme">The theme.</param>
    /// <returns>Its own files, then the shared ones.</returns>
    public IEnumerable<string> FilesOf(ThemeChoice theme) => Files.Select(file => $"{theme.Folder}/{file}").Concat(SharedFiles.Select(file => $"Shared/{file}"));
}
