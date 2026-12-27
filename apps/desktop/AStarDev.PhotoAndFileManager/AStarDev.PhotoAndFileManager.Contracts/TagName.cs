namespace AStarDev.PhotoAndFileManager.Contracts;

/// <summary>One tag.</summary>
/// <param name="Text">The term's text; matched ignoring case and extra spaces.</param>
/// <param name="Category">The category's name; matched ignoring case.</param>
public sealed record TagName(string Text, string Category)
{
    /// <summary>Returns a redacted form, because a tag can name a person.</summary>
    public override string ToString() => "TagName(redacted)";
}
