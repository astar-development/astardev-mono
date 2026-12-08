using System.Globalization;

namespace AStarDev.CloudSync.Presentation.Localisation;

/// <summary>Formats with one <see cref="CultureInfo"/>, chosen when the service is created and changed by <see cref="Use"/> when the language changes.</summary>
/// <param name="cultureName">The starting culture, a name such as <c>en-GB</c>.</param>
/// <param name="clock">Supplies the local time zone and what day it is; the system clock when <see langword="null"/>.</param>
internal sealed class CultureService(string cultureName, TimeProvider? clock = null) : ICultureService
{
    private const double BytesPerUnit = 1024;
    private const long MinutesPerHour = 60;
    private const long MinutesPerDay = 1440;
    private static readonly string[] byteUnits = ["KiB", "MiB", "GiB", "TiB"];
    private readonly TimeProvider time = clock ?? TimeProvider.System;

    /// <inheritdoc/>
    public CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo(cultureName);

    /// <inheritdoc/>
    public TimeZoneInfo TimeZone => time.LocalTimeZone;

    /// <inheritdoc/>
    public void Use(string cultureName) => Culture = CultureInfo.GetCultureInfo(cultureName);

    /// <inheritdoc/>
    public string FormatDate(DateTimeOffset value) => Local(value).ToString("d", Culture);

    /// <inheritdoc/>
    public string FormatTime(DateTimeOffset value) => Local(value).ToString("t", Culture);

    /// <inheritdoc/>
    public string FormatMoment(DateTimeOffset value) => Local(value).Date == Local(time.GetUtcNow()).Date ? FormatTime(value) : Local(value).ToString("g", Culture);

    /// <inheritdoc/>
    public string FormatNumber(long value) => value.ToString("N0", Culture);

    /// <inheritdoc/>
    public string FormatDecimal(double value) => value.ToString("0.##", Culture);

    /// <inheritdoc/>
    public string FormatBytes(long bytes)
    {
        if (bytes < BytesPerUnit) return $"{FormatNumber(bytes)} B";

        var size = bytes / BytesPerUnit;
        var unit = 0;
        // Rounded before comparing, so a value just under the next unit never shows as "1,024.0".
        while (Math.Round(size, 1, MidpointRounding.AwayFromZero) >= BytesPerUnit && unit < byteUnits.Length - 1)
        {
            size /= BytesPerUnit;
            unit++;
        }

        return $"{size.ToString("N1", Culture)} {byteUnits[unit]}";
    }

    /// <inheritdoc/>
    public string FormatPercent(double percent) => (percent / 100).ToString("P1", Culture);

    /// <inheritdoc/>
    public string FormatRate(double? itemsPerSecond, ILocalisationService texts)
        => itemsPerSecond is { } rate ? texts.Format(CommonText.Rate, ("rate", rate.ToString("N1", Culture))) : texts.Get(CommonText.Unknown);

    /// <inheritdoc/>
    public string FormatDuration(TimeSpan? duration, ILocalisationService texts)
    {
        if (duration is not { } known) return texts.Get(CommonText.Unknown);
        if (known < TimeSpan.FromMinutes(1)) return texts.Get(CommonText.Duration_LessThanAMinute);

        var minutes = (long)Math.Round(known.TotalMinutes, MidpointRounding.AwayFromZero);

        return minutes switch
        {
            < MinutesPerHour => Part(texts, CommonText.Duration_Minutes, minutes),
            < MinutesPerDay => Parts(texts, CommonText.Duration_Hours, minutes / MinutesPerHour, CommonText.Duration_Minutes, minutes % MinutesPerHour),
            _ => Parts(texts, CommonText.Duration_Days, minutes / MinutesPerDay, CommonText.Duration_Hours, minutes % MinutesPerDay / MinutesPerHour)
        };
    }

    /// <inheritdoc/>
    public string FormatValue(object? value) => value switch
    {
        null => string.Empty,
        DateTimeOffset moment => FormatDate(moment),
        int or long or short or byte => FormatNumber(Convert.ToInt64(value, Culture)),
        IFormattable formattable => formattable.ToString(null, Culture),
        _ => value.ToString() ?? string.Empty
    };

    private static string Part(ILocalisationService texts, LocalisationKey key, long count) => texts.FormatCount(key, count, ("count", count));

    private static string Parts(ILocalisationService texts, LocalisationKey wholeKey, long whole, LocalisationKey restKey, long rest)
        => rest == 0 ? Part(texts, wholeKey, whole) : $"{Part(texts, wholeKey, whole)} {Part(texts, restKey, rest)}";

    private DateTimeOffset Local(DateTimeOffset value) => TimeZoneInfo.ConvertTime(value, TimeZone);
}
