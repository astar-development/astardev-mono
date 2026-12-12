namespace AStarDev.Desktop.Theming;

/// <summary>Why a theme could not be applied.</summary>
public abstract record ThemeSwitchError;

/// <summary>No Avalonia application is running, so there is nothing to apply a theme to.</summary>
public sealed record ThemeSwitchNoApplication : ThemeSwitchError;

/// <summary>The app offers no theme by that name.</summary>
/// <param name="Theme">The theme name asked for.</param>
public sealed record ThemeSwitchUnknownTheme(string Theme) : ThemeSwitchError;
