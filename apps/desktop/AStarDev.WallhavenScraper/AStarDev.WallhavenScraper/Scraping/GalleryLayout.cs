using Avalonia.Data.Converters;

namespace AStarDev.WallhavenScraper.Scraping;

/// <summary>The Run page gallery's grid: <see cref="Columns"/> columns across the full width, each tile centred in its column so the backdrop shows between tiles.</summary>
internal static class GalleryLayout
{
    /// <summary>How many columns the gallery shows.</summary>
    public const int Columns = 4;

    /// <summary>The smallest gap, in pixels, kept beside a tile inside its column.</summary>
    public const double ColumnMargin = 16;

    /// <summary>Converts the slider's tile width and the gallery's width to the width a tile is drawn at.</summary>
    public static FuncMultiValueConverter<double, double> TileWidthConverter { get; } = new(values =>
    {
        var widths = values.ToArray();

        return TileWidth(widths[0], widths[1]);
    });

    /// <summary>The width a tile is drawn at: the slider's width, but never wider than its column less <see cref="ColumnMargin"/>.</summary>
    /// <param name="sliderWidth">The tile width chosen with the slider, in pixels.</param>
    /// <param name="galleryWidth">The gallery's width, in pixels; zero before it is laid out.</param>
    /// <returns>The tile width, in pixels; the slider's width before the gallery is laid out, and never below zero.</returns>
    public static double TileWidth(double sliderWidth, double galleryWidth)
        => galleryWidth <= 0 ? sliderWidth : Math.Max(0, Math.Min(sliderWidth, (galleryWidth / Columns) - ColumnMargin));
}
