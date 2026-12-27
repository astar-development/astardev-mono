using Avalonia.Markup.Xaml;

namespace AStarDev.PhotoAndFileManager.Localisation;

/// <summary>XAML markup extension giving the localised text for a key: <c>Text="{loc:Loc {x:Static loc:PhotoManagerText.WindowTitle}}"</c>.</summary>
/// <param name="key">The resource key.</param>
public sealed class LocExtension(LocalisationKey key) : MarkupExtension
{
    /// <summary>The text for the key. Without a service yet (designer) it is the key itself.</summary>
    public override object ProvideValue(IServiceProvider serviceProvider) => LocalisationHost.Service?.Get(key) ?? key.ToString();
}

/// <summary>Hands the composed <see cref="LocalisationService"/> to XAML, which cannot take constructor injection.</summary>
internal static class LocalisationHost
{
    /// <summary>The service <see cref="LocExtension"/> reads; set by the application before its first window is built.</summary>
    public static LocalisationService? Service { get; set; }
}
