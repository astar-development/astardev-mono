using System.Globalization;
using LiveChartsCore;
using LiveChartsCore.Kernel;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;

namespace AStarDev.PhotoAndFileManager.Dashboard;

/// <summary>
/// A single-series bar chart, ready to bind to a LiveCharts <c>CartesianChart</c>: one hue, no legend, thin bars with rounded ends, a recessive value axis starting at zero and a tooltip per bar.
/// Horizontal charts list the bars top down in the order given.
/// </summary>
internal sealed class BarChart
{
    private const double BarWidth = 18;
    private const double Corner = 4;
    private const float TextSize = 12;
    private const double ColumnChartHeight = 220;
    private const double RowHeight = 26;
    private const double AxisHeight = 48;

    /// <summary>Draws <paramref name="bars"/>.</summary>
    /// <param name="bars">The bars, in reading order: left to right, or top down when <paramref name="horizontal"/>.</param>
    /// <param name="horizontal">Whether the bars run left to right from a vertical category axis.</param>
    /// <param name="palette">The colours.</param>
    /// <param name="count">Formats a value for the value axis and the tooltip.</param>
    public BarChart(IReadOnlyList<ChartBar> bars, bool horizontal, ChartPalette palette, Func<long, string> count)
    {
        Bars = bars;
        Horizontal = horizontal;
        Palette = palette;

        var drawn = horizontal ? bars.Reverse().ToArray() : [.. bars];
        var labels = drawn.Select(bar => bar.Label).ToArray();
        var values = drawn.Select(bar => bar.Value).ToArray();
        string Label(ChartPoint point) => point.Index < labels.Length ? labels[point.Index] : string.Empty;
        string Value(ChartPoint point) => point.Index < values.Length ? count(values[point.Index]) : string.Empty;

        var category = new Axis
        {
            Labels = labels,
            LabelsPaint = Paint(palette.Text),
            TextSize = TextSize,
            SeparatorsPaint = null,
            TicksPaint = null,
            MinStep = 1,
            ForceStepToMin = horizontal
        };
        var value = new Axis
        {
            MinLimit = 0,
            Labeler = number => Compact((long)Math.Round(number)),
            LabelsPaint = Paint(palette.Text),
            TextSize = TextSize,
            SeparatorsPaint = new SolidColorPaint(SKColor.Parse(palette.Grid), 1),
            ZeroPaint = new SolidColorPaint(SKColor.Parse(palette.Baseline), 1),
            TicksPaint = null
        };

        if (horizontal)
        {
            Series = [new RowSeries<long> { Values = values, Fill = Paint(palette.Series), Rx = Corner, Ry = Corner, MaxBarWidth = BarWidth, Padding = 2, XToolTipLabelFormatter = Value, YToolTipLabelFormatter = Label }];
            XAxes = [value];
            YAxes = [category];
        }
        else
        {
            Series = [new ColumnSeries<long> { Values = values, Fill = Paint(palette.Series), Rx = Corner, Ry = Corner, MaxBarWidth = BarWidth, Padding = 2, XToolTipLabelFormatter = Label, YToolTipLabelFormatter = Value }];
            XAxes = [category];
            YAxes = [value];
        }

        Height = horizontal ? Math.Max(bars.Count, 3) * RowHeight + AxisHeight : ColumnChartHeight;
        TooltipText = Paint(palette.Text);
        TooltipBackground = Paint(palette.Surface);
    }

    /// <summary>A chart with no bars, shown before any figures arrive.</summary>
    public static BarChart Empty(bool horizontal, ChartPalette palette) => new([], horizontal, palette, value => value.ToString(CultureInfo.InvariantCulture));

    /// <summary>The bars, in reading order.</summary>
    public IReadOnlyList<ChartBar> Bars { get; }

    /// <summary>Whether the bars run left to right.</summary>
    public bool Horizontal { get; }

    /// <summary>The colours the chart is drawn in.</summary>
    public ChartPalette Palette { get; }

    /// <summary>How tall to draw the chart: a fixed height for columns, and room for every bar when horizontal.</summary>
    public double Height { get; }

    /// <summary>The one series.</summary>
    public ISeries[] Series { get; }

    /// <summary>The horizontal axis.</summary>
    public Axis[] XAxes { get; }

    /// <summary>The vertical axis.</summary>
    public Axis[] YAxes { get; }

    /// <summary>The tooltip's text paint.</summary>
    public SolidColorPaint TooltipText { get; }

    /// <summary>The tooltip's background paint.</summary>
    public SolidColorPaint TooltipBackground { get; }

    /// <summary>A value axis label short enough not to collide with its neighbours: 950, 50K, 1.2M.</summary>
    public static string Compact(long value) => Math.Abs(value) switch
    {
        < 1_000 => value.ToString(CultureInfo.InvariantCulture),
        < 1_000_000 => (value / 1_000d).ToString("0.#", CultureInfo.InvariantCulture) + "K",
        _ => (value / 1_000_000d).ToString("0.#", CultureInfo.InvariantCulture) + "M"
    };

    private static SolidColorPaint Paint(string hex) => new(SKColor.Parse(hex));
}
