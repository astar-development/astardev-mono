using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.Memories;

namespace AStarDev.PhotoManager.TestsUnit.Memories;

public sealed class GazetteerShould
{
    private static readonly Gazetteer Places = new();

    [Theory]
    [InlineData(48.8584, 2.2945, "Paris, France")]
    [InlineData(36.7213, -4.4214, "Málaga, Spain")]
    [InlineData(51.5007, -0.1246, "London, United Kingdom")]
    [InlineData(-33.8568, 151.2153, "Sydney, Australia")]
    public void name_the_nearest_town_and_its_country(double latitude, double longitude, string expected)
        => Places.Nearest(latitude, longitude).ShouldBe(Option.Some(expected));

    [Fact]
    public void look_across_the_antimeridian()
        => Places.Nearest(-16.80, -179.9).ShouldBeOfType<Option<string>.Some>().Value.ShouldEndWith(", Fiji");

    [Fact]
    public void name_nothing_in_the_middle_of_the_ocean()
        => Places.Nearest(-30.0, -130.0).ShouldBe(Option.None<string>());
}
