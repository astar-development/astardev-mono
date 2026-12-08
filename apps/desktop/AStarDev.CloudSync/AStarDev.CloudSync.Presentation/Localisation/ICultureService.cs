using System.Globalization;

namespace AStarDev.CloudSync.Presentation.Localisation;

/// <summary>Owns date, time and number formatting, so view models hand over raw values and never format them.</summary>
internal interface ICultureService
{
    /// <summary>The culture every value is formatted with. It follows the language of the texts.</summary>
    public CultureInfo Culture { get; }

    /// <summary>The local time zone every date and time is shown in.</summary>
    public TimeZoneInfo TimeZone { get; }

    /// <summary>Formats every later value with the culture named <paramref name="cultureName"/>, such as <c>es-ES</c>. Values already formatted keep their text.</summary>
    public void Use(string cultureName);

    /// <summary>Formats the local calendar date of <paramref name="value"/> in the short date pattern of <see cref="Culture"/>.</summary>
    public string FormatDate(DateTimeOffset value);

    /// <summary>Formats the local time of day of <paramref name="value"/> in the short time pattern of <see cref="Culture"/>.</summary>
    public string FormatTime(DateTimeOffset value);

    /// <summary>Formats <paramref name="value"/> as its local time of day, with the date before it when that day is not today.</summary>
    public string FormatMoment(DateTimeOffset value);

    /// <summary>Formats <paramref name="value"/> with the digit grouping of <see cref="Culture"/> and no decimals.</summary>
    public string FormatNumber(long value);

    /// <summary>Formats <paramref name="value"/> with at most two decimals and the decimal separator of <see cref="Culture"/>.</summary>
    public string FormatDecimal(double value);

    /// <summary>Formats a size: whole bytes under 1,024, otherwise one decimal in KiB, MiB, GiB or TiB, each 1,024 times the one before.</summary>
    public string FormatBytes(long bytes);

    /// <summary>Formats <paramref name="percent"/>, where 100 is the whole, with one decimal and the percent pattern of <see cref="Culture"/>.</summary>
    public string FormatPercent(double percent);

    /// <summary>Formats a throughput in items a second with one decimal; <see langword="null"/> is the word for unknown.</summary>
    /// <param name="itemsPerSecond">The rate, or <see langword="null"/> while it is not known.</param>
    /// <param name="texts">Supplies the unit and the word for unknown.</param>
    public string FormatRate(double? itemsPerSecond, ILocalisationService texts);

    /// <summary>Formats a length of time rounded to the nearest minute: minutes under an hour, then hours and minutes, then from a day days and hours, leaving out a part that is zero. Under 60 seconds is "less than a minute"; <see langword="null"/> is the word for unknown.</summary>
    /// <param name="duration">The length of time, or <see langword="null"/> while it is not known.</param>
    /// <param name="texts">Supplies the words.</param>
    public string FormatDuration(TimeSpan? duration, ILocalisationService texts);

    /// <summary>Formats any value with <see cref="Culture"/>: dates, times and numbers by culture rules, anything else by <c>ToString</c>; <see langword="null"/> is empty text.</summary>
    public string FormatValue(object? value);
}
