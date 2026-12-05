namespace AStarDev.WallhavenScraper.Configuration;

/// <summary>The id Wallhaven gives a tag; a search category is a search for one tag id.</summary>
/// <param name="Value">The numeric tag id.</param>
public readonly record struct WallhavenTagId(long Value);

/// <summary>The id Wallhaven gives a wallpaper, for example <c>94x38z</c>.</summary>
/// <param name="Value">The wallpaper id.</param>
public readonly record struct WallpaperId(string Value);

/// <summary>The Wallhaven API key. <see cref="ToString"/> never shows it, so a key that reaches a log line or a record's text stays hidden.</summary>
/// <param name="Value">The key itself; empty when none is set.</param>
public readonly record struct ApiKey(string Value)
{
    /// <summary>No key set.</summary>
    public static ApiKey None => new(string.Empty);

    /// <summary>Whether a key is set.</summary>
    public bool IsSet => !string.IsNullOrEmpty(Value);

    /// <summary>A marker saying whether a key is set, never the key.</summary>
    public override string ToString() => IsSet ? "[set]" : "[none]";
}
