using AStarDev.PhotoAndFileManager.Events;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Events;

public sealed class TripDetectionShould
{
    private static readonly GeoPoint Home = new(51.5, -0.12);
    private static readonly GeoPoint Malaga = new(36.72, -4.42);
    private static readonly GeoPoint Brighton = new(50.82, -0.14);
    private static readonly DateTime June = new(2019, 6, 1, 10, 0, 0);

    [Fact]
    public void not_count_a_day_trip()
        => TripDetection.Find([Event(1, 0, 10, Malaga)], Home, 100).ShouldBeEmpty();

    [Fact]
    public void find_a_week_away_including_events_without_a_location()
    {
        var trips = TripDetection.Find([Event(1, -48, 2, Home), Event(2, 0, 10, Malaga), Event(3, 24, 2), Event(4, 144, 10, Malaga), Event(5, 200, 2, Home)], Home, 100);

        trips.ShouldHaveSingleItem().Select(photoEvent => photoEvent.Id).ShouldBe([2, 3, 4]);
    }

    [Fact]
    public void split_two_trips_with_a_day_at_home_between_them()
    {
        var trips = TripDetection.Find([Event(1, 0, 30, Malaga), Event(2, 48, 4, Home), Event(3, 72, 30, Malaga)], Home, 100);

        trips.Select(trip => trip.Select(photoEvent => photoEvent.Id)).ShouldBe([[1], [3]]);
    }

    [Fact]
    public void not_count_a_place_nearer_than_the_rule()
        => TripDetection.Find([Event(1, 0, 30, Brighton)], Home, 100).ShouldBeEmpty();

    [Fact]
    public void find_no_trips_without_a_home()
        => TripDetection.Find([Event(1, 0, 30, Malaga)], null, 100).ShouldBeEmpty();

    [Fact]
    public void propose_home_where_photos_were_taken_on_the_most_days()
    {
        var photos = Enumerable.Range(0, 30).Select(day => (June.AddDays(day), 51.501, -0.121))
            .Concat(Enumerable.Range(0, 200).Select(photo => (June.AddDays(40).AddMinutes(photo), 36.72, -4.42)));

        var home = TripDetection.ProposeHome(photos).ShouldNotBeNull();

        home.Latitude.ShouldBe(51.501, 1e-9);
        home.Longitude.ShouldBe(-0.121, 1e-9);
        TripDetection.ProposeHome([]).ShouldBeNull();
    }

    [Fact]
    public void name_a_trip_after_its_town_and_country_or_its_main_towns_across_countries()
    {
        TripNames.Places([("Málaga", "Spain"), ("Málaga", "Spain"), ("Nerja", "Spain"), (null, null)]).ShouldBe("Málaga, Spain");
        TripNames.Places([("Paris", "France"), ("Paris", "France"), ("Rome", "Italy"), ("Nice", "France"), ("Milan", "Italy"), ("Milan", "Italy")]).ShouldBe("Milan, Paris, Nice");
        TripNames.Places([(null, null)]).ShouldBe(string.Empty);
    }

    private static TripEvent Event(long id, double startHours, double hours, GeoPoint? centre = null)
        => new(id, June.AddHours(startHours), June.AddHours(startHours + hours), centre, null);
}
