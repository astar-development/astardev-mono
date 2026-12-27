using System.Globalization;

namespace AStarDev.PhotoAndFileManager.Dashboard;

/// <summary>Formats sizes in decimal units (1 KB = 1,000 bytes), as GNOME Files and most Linux tools show them.</summary>
internal static class ByteSize
{
    private static readonly string[] Units = ["KB", "MB", "GB", "TB", "PB"];

    /// <summary>The size in the largest unit it reaches, with one decimal place below 10 and none from 10: <c>999 B</c>, <c>1.5 MB</c>, <c>120 MB</c>.</summary>
    public static string Format(long bytes, CultureInfo culture)
    {
        if (bytes < 1_000) return string.Create(culture, $"{bytes} B");

        var value = (double)bytes;
        var unit = -1;
        while (value >= 1_000 && unit < Units.Length - 1)
        {
            value /= 1_000;
            unit++;
        }

        return value < 10 ? string.Create(culture, $"{Math.Floor(value * 10) / 10:0.0} {Units[unit]}") : string.Create(culture, $"{Math.Floor(value):0} {Units[unit]}");
    }
}
