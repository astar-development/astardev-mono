using System.Globalization;

namespace AStarDev.CloudSync.UI.Localisation;

/// <summary>Formats with one <see cref="CultureInfo"/>, chosen when the service is created and changed by <see cref="Use"/> when the language changes.</summary>
/// <param name="cultureName">The starting culture, a name such as <c>en-GB</c>.</param>
internal sealed class CultureService(string cultureName) : ICultureService
{
    /// <inheritdoc/>
    public CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo(cultureName);

    /// <inheritdoc/>
    public void Use(string cultureName) => Culture = CultureInfo.GetCultureInfo(cultureName);

    /// <inheritdoc/>
    public string FormatDate(DateTimeOffset value) => value.ToString("d", Culture);

    /// <inheritdoc/>
    public string FormatTime(DateTimeOffset value) => value.ToString("t", Culture);

    /// <inheritdoc/>
    public string FormatNumber(long value) => value.ToString("N0", Culture);

    /// <inheritdoc/>
    public string FormatValue(object? value) => value switch
    {
        null => string.Empty,
        DateTimeOffset moment => FormatDate(moment),
        int or long or short or byte => FormatNumber(Convert.ToInt64(value, Culture)),
        IFormattable formattable => formattable.ToString(null, Culture),
        _ => value.ToString() ?? string.Empty
    };
}
