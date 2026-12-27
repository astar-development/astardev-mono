using AStarDev.CloudSync.IPC;
using AStarDev.PhotoManager.Dashboard;
using AStarDev.PhotoManager.Localisation;
using AStarDev.PhotoManager.TestsUnit.Daemon;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;

namespace AStarDev.PhotoManager.TestsUnit.Dashboard;

public sealed class DashboardChartsShould
{
    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void start_out_with_empty_charts()
    {
        var dashboard = Dashboard(new FakeDaemon());

        dashboard.DailyChart.Bars.ShouldBeEmpty();
        dashboard.SizeChart.Bars.ShouldBeEmpty();
        dashboard.TypeChart.Bars.ShouldBeEmpty();
        dashboard.CategoryChart.Bars.ShouldBeEmpty();
    }

    [Fact]
    public async Task chart_new_files_per_day_oldest_first_labelled_by_day()
    {
        var dashboard = await LoadedAsync(Empty() with { NewFilesByDay = [new DailyNewFilesView(new DateOnly(2026, 12, 10), 4), new DailyNewFilesView(new DateOnly(2026, 12, 11), 0)] });

        dashboard.DailyChart.Bars.ShouldBe([new ChartBar("10 Dec", 4), new ChartBar("11 Dec", 0)]);
        dashboard.DailyChart.Horizontal.ShouldBeFalse();
    }

    [Fact]
    public async Task chart_the_files_in_each_size_band_largest_band_first()
    {
        var dashboard = await LoadedAsync(Empty() with { SizeBands = [new SizeBandView(1_000_000, null, 2, 30_000_000), new SizeBandView(0, 1_000_000, 3, 1_500)] });

        dashboard.SizeChart.Bars.ShouldBe([new ChartBar("1.0 MB and over", 2), new ChartBar("Under 1.0 MB", 3)]);
        dashboard.SizeChart.Horizontal.ShouldBeTrue();
    }

    [Fact]
    public async Task chart_the_ten_commonest_types_and_fold_the_rest_into_other()
    {
        var types = Enumerable.Range(0, 12).Select(index => new FileTypeView($"t{index}", 20 - index, 1)).ToList();
        var listed = types.Sum(type => type.FileCount);
        var dashboard = await LoadedAsync(Empty() with { FileCount = listed + 5, Types = types });

        var bars = dashboard.TypeChart.Bars;
        bars.Count.ShouldBe(11);
        bars.Take(10).ShouldBe([.. types.Take(10).Select(type => new ChartBar(type.Extension, type.FileCount))]);
        bars[^1].ShouldBe(new ChartBar(English.Get(PhotoManagerText.OtherTypes), 10 + 9 + 5));
    }

    [Fact]
    public async Task leave_out_other_when_the_charted_types_cover_every_file()
    {
        var dashboard = await LoadedAsync(Empty() with { FileCount = 6, Types = [new FileTypeView("jpg", 5, 1), new FileTypeView("", 1, 1)] });

        dashboard.TypeChart.Bars.ShouldBe([new ChartBar("jpg", 5), new ChartBar(English.Get(PhotoManagerText.NoExtension), 1)]);
    }

    [Fact]
    public async Task chart_the_ten_largest_categories_then_the_uncategorised()
    {
        var categories = Enumerable.Range(0, 12).Select(index => new CategoryCountView($"c{index}", 20 - index)).ToList();
        var dashboard = await LoadedAsync(Empty() with { Categories = categories, UncategorisedCount = 7 });

        dashboard.CategoryChart.Bars.ShouldBe([.. categories.Take(10).Select(category => new ChartBar(category.Name, category.FileCount)), new ChartBar(English.Get(PhotoManagerText.Uncategorised), 7)]);
    }

    [Fact]
    public void draw_one_series_in_the_palette_colour_with_a_label_per_bar()
    {
        var chart = new BarChart([new ChartBar("a", 1), new ChartBar("b", 2)], horizontal: false, ChartPalette.Light, Count);

        var series = chart.Series.ShouldHaveSingleItem().ShouldBeOfType<ColumnSeries<long>>();
        series.Values.ShouldBe([1L, 2L]);
        series.Fill.ShouldBeOfType<SolidColorPaint>().Color.ShouldBe(SKColor.Parse(ChartPalette.Light.Series));
        chart.XAxes.ShouldHaveSingleItem().Labels.ShouldBe(["a", "b"]);
    }

    [Fact]
    public void draw_horizontal_bars_top_down_in_the_listed_order()
    {
        var chart = new BarChart([new ChartBar("first", 9), new ChartBar("second", 4)], horizontal: true, ChartPalette.Dark, Count);

        var series = chart.Series.ShouldHaveSingleItem().ShouldBeOfType<RowSeries<long>>();
        series.Values.ShouldBe([4L, 9L]);
        series.Fill.ShouldBeOfType<SolidColorPaint>().Color.ShouldBe(SKColor.Parse(ChartPalette.Dark.Series));
        chart.YAxes.ShouldHaveSingleItem().Labels.ShouldBe(["second", "first"]);
    }

    [Fact]
    public void make_room_for_every_horizontal_bar()
    {
        var few = new BarChart([new ChartBar("a", 1)], horizontal: true, ChartPalette.Light, Count);
        var many = new BarChart([.. Enumerable.Range(0, 11).Select(index => new ChartBar($"b{index}", index))], horizontal: true, ChartPalette.Light, Count);

        many.Height.ShouldBeGreaterThan(few.Height);
    }

    [Theory]
    [InlineData(950, "950")]
    [InlineData(50_000, "50K")]
    [InlineData(1_250_000, "1.3M")]
    public void shorten_value_axis_labels(long value, string expected) => BarChart.Compact(value).ShouldBe(expected);

    [Fact]
    public async Task redraw_the_charts_in_the_dark_palette()
    {
        var dashboard = await LoadedAsync(Empty() with { NewFilesByDay = [new DailyNewFilesView(new DateOnly(2026, 12, 11), 1)] });

        dashboard.Palette = ChartPalette.Dark;

        dashboard.DailyChart.Palette.ShouldBe(ChartPalette.Dark);
        dashboard.TypeChart.Palette.ShouldBe(ChartPalette.Dark);
        dashboard.DailyChart.Bars.ShouldBe([new ChartBar("11 Dec", 1)]);
    }

    private static string Count(long value) => value.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

    private static FileStatisticsView Empty() => new(0, 0, new NewFilesView(0, 0, 0), [], [], [], [], 0);

    private static async Task<DashboardViewModel> LoadedAsync(FileStatisticsView statistics)
    {
        var dashboard = Dashboard(new FakeDaemon { Statistics = statistics });
        await dashboard.RefreshAsync(Token);

        return dashboard;
    }

    private static DashboardViewModel Dashboard(FakeDaemon daemon)
        => new(new CloudSyncFileStatistics(() => daemon, English), English, System.Globalization.CultureInfo.GetCultureInfo("en-GB"), TimeProvider.System, action => action());
}
