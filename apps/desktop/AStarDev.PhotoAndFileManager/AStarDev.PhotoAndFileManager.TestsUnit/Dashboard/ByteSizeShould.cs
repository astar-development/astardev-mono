using System.Globalization;
using AStarDev.PhotoAndFileManager.Dashboard;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Dashboard;

public sealed class ByteSizeShould
{
    private static readonly CultureInfo British = CultureInfo.GetCultureInfo("en-GB");

    [Theory]
    [InlineData(0L, "0 B")]
    [InlineData(999L, "999 B")]
    [InlineData(1_000L, "1.0 KB")]
    [InlineData(1_500_000L, "1.5 MB")]
    [InlineData(120_000_000L, "120 MB")]
    [InlineData(1_000_000_000L, "1.0 GB")]
    [InlineData(2_345_000_000_000L, "2.3 TB")]
    public void use_decimal_units_with_one_decimal_place_below_ten(long bytes, string expected)
        => ByteSize.Format(bytes, British).ShouldBe(expected);

    [Fact]
    public void use_the_culture_decimal_separator()
        => ByteSize.Format(1_500_000, CultureInfo.GetCultureInfo("es-ES")).ShouldBe("1,5 MB");
}
