using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Markup.Xaml;

namespace AStarDev.CloudSync.UI.Localisation;

/// <summary>XAML markup extension giving the localised text for a key: <c>Text="{loc:Loc Common.Connect}"</c>.</summary>
/// <param name="key">The resource key, for example <c>Common.Connect</c>.</param>
public sealed class LocExtension(string key) : MarkupExtension
{
    /// <summary>A binding to the text for the key, read again whenever the language changes. Without a service yet (designer, tests) it is the key itself.</summary>
    public override object ProvideValue(IServiceProvider serviceProvider) => LocalisationHost.Service is { } service ? TextOf(service, key) : key;

    private static Binding TextOf(ILocalisationService service, string key) => new(nameof(ILocalisationService.Language)) { Source = service, Mode = BindingMode.OneWay, Converter = new FuncValueConverter<string, string>(_ => service.Get(key)) };
}
