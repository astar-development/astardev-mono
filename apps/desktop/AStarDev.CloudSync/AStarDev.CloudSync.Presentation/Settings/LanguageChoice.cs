using System.Globalization;

namespace AStarDev.CloudSync.Presentation.Settings;

/// <summary>One entry of the language list, named in its own language so a reader of any language can find theirs.</summary>
/// <param name="Code">The language tag, such as <c>es-ES</c>.</param>
/// <param name="Name">The native name, such as <c>español (España)</c>.</param>
internal sealed record LanguageChoice(string Code, string Name)
{
    /// <summary>The entry for <paramref name="code"/>, named by .NET's culture data.</summary>
    public static LanguageChoice For(string code) => new(code, CultureInfo.GetCultureInfo(code).NativeName);

    /// <summary>The native name, which the list shows.</summary>
    public override string ToString() => Name;
}
