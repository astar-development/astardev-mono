using AStarDev.CloudSync.Presentation.Localisation;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Markup.Xaml;

namespace AStarDev.CloudSync.UI.Localisation;

/// <summary>XAML markup extension giving the localised text for a key: <c>Text="{loc:Loc {x:Static loc:CommonText.Connect}}"</c>.</summary>
/// <remarks>Creates a binding for a typed localisation key.</remarks>
/// <param name="key">The resource key.</param>
public sealed class LocExtension(LocalisationKey key) : MarkupExtension
{
    private readonly LocalisationKey key = key;

    /// <summary>Creates a binding for a resource key supplied as a string.</summary>
    /// <param name="key">The resource key.</param>
    public LocExtension(string key) : this(LocalisationKey.From(key))
    {
    }

    /// <summary>A binding to the text for the key, read again whenever the language changes. Without a service yet (designer, tests) it is the key itself.</summary>
    public override object ProvideValue(IServiceProvider serviceProvider) => LocalisationHost.Service is { } service ? TextOf(service, key) : key.Value;

    private static Binding TextOf(ILocalisationService service, LocalisationKey key) => new(nameof(ILocalisationService.Language)) { Source = service, Mode = BindingMode.OneWay, Converter = new FuncValueConverter<string, string>(_ => service.Get(key)) };
}
