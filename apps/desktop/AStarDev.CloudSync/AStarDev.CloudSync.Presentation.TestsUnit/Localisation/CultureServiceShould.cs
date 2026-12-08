using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Presentation.TestsUnit.Localisation;

public sealed class CultureServiceShould
{
    private static readonly DateTimeOffset Moment = new(2026, 11, 21, 15, 30, 0, TimeSpan.Zero);

    private static CultureService Create(string name = "en-GB", int offsetHours = 0) => new(name, new FixedZoneTime(Moment, TimeSpan.FromHours(offsetHours)));

    private static LocalisationService Texts(CultureService culture)
        => new(culture, LocalisationCatalogue.LoadAll(typeof(LocalisationCatalogue).Assembly).ShouldBeOfType<Ok<IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>, LocalisationError>>().Value, "en-GB");

    [Fact]
    public void format_dates_for_the_active_culture()
    {
        var british = Create();
        var american = Create("en-US");

        british.FormatDate(Moment).ShouldBe("21/11/2026");
        american.FormatDate(Moment).ShouldBe("11/21/2026");
    }

    [Fact]
    public void format_with_the_culture_it_was_switched_to()
    {
        var culture = Create();

        culture.Use("en-US");

        culture.FormatDate(Moment).ShouldBe("11/21/2026");
    }

    [Fact]
    public void format_times_for_the_active_culture() => Create().FormatTime(Moment).ShouldBe("15:30");

    [Fact]
    public void format_numbers_with_the_group_separator_of_the_active_culture()
    {
        Create().FormatNumber(1234567).ShouldBe("1,234,567");
        Create("es-ES").FormatNumber(1234567).ShouldBe("1.234.567");
    }

    [Fact]
    public void show_dates_and_times_in_local_time()
    {
        var culture = Create(offsetHours: 10);

        culture.FormatDate(Moment).ShouldBe("22/11/2026");
        culture.FormatTime(Moment).ShouldBe("01:30");
        culture.FormatValue(Moment).ShouldBe("22/11/2026");
    }

    [Theory]
    [InlineData(0, "15:30")]
    [InlineData(-15, "00:30")]
    [InlineData(-16, "20/11/2026 23:30")]
    [InlineData(9, "22/11/2026 00:30")]
    public void show_the_date_beside_the_time_only_when_the_value_is_not_today(int hours, string expected)
        => Create().FormatMoment(Moment.AddHours(hours)).ShouldBe(expected);

    [Fact]
    public void decide_today_by_the_local_day() => Create(offsetHours: 10).FormatMoment(Moment.AddHours(-2)).ShouldBe("21/11/2026 23:30");

    [Theory]
    [InlineData(0L, "0 B")]
    [InlineData(1023L, "1,023 B")]
    [InlineData(1024L, "1.0 KiB")]
    [InlineData(1536L, "1.5 KiB")]
    [InlineData(1048524L, "1,023.9 KiB")]
    [InlineData(1048575L, "1.0 MiB")]
    [InlineData(1048576L, "1.0 MiB")]
    [InlineData(1073741824L, "1.0 GiB")]
    [InlineData(1099511627776L, "1.0 TiB")]
    [InlineData(1125899906842624L, "1,024.0 TiB")]
    public void show_bytes_in_the_largest_binary_unit_with_one_decimal_above_bytes(long bytes, string expected)
        => Create().FormatBytes(bytes).ShouldBe(expected);

    [Fact]
    public void show_bytes_with_the_separators_of_the_active_culture() => Create("es-ES").FormatBytes(1536).ShouldBe("1,5 KiB");

    [Theory]
    [InlineData(50d, "50.0%")]
    [InlineData(33.3, "33.3%")]
    [InlineData(100d, "100.0%")]
    public void show_a_percentage_with_one_decimal(double percent, string expected) => Create().FormatPercent(percent).ShouldBe(expected);

    [Theory]
    [InlineData(4232d, "4,232.0 items/sec")]
    [InlineData(0.33, "0.3 items/sec")]
    [InlineData(0d, "0.0 items/sec")]
    [InlineData(null, "unknown")]
    public void show_a_rate_with_one_decimal_and_an_absent_one_as_unknown(double? rate, string expected)
    {
        var culture = Create();

        culture.FormatRate(rate, Texts(culture)).ShouldBe(expected);
    }

    [Theory]
    [InlineData(0, "less than a minute")]
    [InlineData(59, "less than a minute")]
    [InlineData(60, "1 minute")]
    [InlineData(89, "1 minute")]
    [InlineData(90, "2 minutes")]
    [InlineData(3569, "59 minutes")]
    [InlineData(3570, "1 hour")]
    [InlineData(3660, "1 hour 1 minute")]
    [InlineData(11520, "3 hours 12 minutes")]
    [InlineData(86400, "1 day")]
    [InlineData(90000, "1 day 1 hour")]
    [InlineData(259740, "3 days")]
    [InlineData(274140, "3 days 4 hours")]
    [InlineData(86400000, "1,000 days")]
    public void show_a_duration_in_days_hours_and_minutes_rounded_to_the_minute(int seconds, string expected)
    {
        var culture = Create();

        culture.FormatDuration(TimeSpan.FromSeconds(seconds), Texts(culture)).ShouldBe(expected);
    }

    [Fact]
    public void show_an_absent_duration_as_unknown()
    {
        var culture = Create();

        culture.FormatDuration(null, Texts(culture)).ShouldBe("unknown");
    }

    [Fact]
    public void show_a_decimal_with_at_most_two_places_in_the_active_culture() => Create("es-ES").FormatDecimal(1234.567).ShouldBe("1234,57");

    [Theory]
    [InlineData(0L, "0 files")]
    [InlineData(1L, "1 file")]
    [InlineData(2L, "2 files")]
    public void pick_the_singular_text_only_for_a_count_of_one(long count, string expected)
    {
        var texts = new LocalisationService(Create(), new Dictionary<string, IReadOnlyDictionary<string, string>> { ["en-GB"] = new Dictionary<string, string> { ["Common.Files"] = "{count} files", ["Common.Files.One"] = "{count} file" } }, "en-GB");

        texts.FormatCount(LocalisationKey.From("Common.Files"), count, ("count", count)).ShouldBe(expected);
    }
}
