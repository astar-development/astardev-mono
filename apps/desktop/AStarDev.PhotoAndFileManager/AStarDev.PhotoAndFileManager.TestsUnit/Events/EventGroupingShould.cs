using AStarDev.PhotoAndFileManager.Events;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Events;

public sealed class EventGroupingShould
{
    private static readonly DateTime Noon = new(2024, 7, 14, 12, 0, 0);

    [Fact]
    public void start_a_new_event_after_a_gap_longer_than_the_rule()
    {
        var groups = EventGrouping.Group([Photo(0), Photo(2.9), Photo(5.8), Photo(9)], EventRules.Default);

        groups.Select(group => group.Count).ShouldBe([3, 1]);
    }

    [Fact]
    public void start_a_new_event_when_the_location_jumps_further_than_the_rule_however_short_the_gap()
    {
        // London, then Paris an hour later (about 340 km), then a photo with no location.
        var groups = EventGrouping.Group([Photo(0, 51.5, -0.12), Photo(1, 48.86, 2.35), Photo(1.5)], EventRules.Default);

        groups.Select(group => group.Count).ShouldBe([1, 2]);
    }

    [Fact]
    public void keep_photos_without_a_location_in_the_event_and_measure_a_jump_from_the_last_photo_with_one()
    {
        // Two photos 10 km apart with a photo without a location between them.
        var groups = EventGrouping.Group([Photo(0, 51.5, -0.12), Photo(0.5), Photo(1, 51.5, 0.02)], EventRules.Default);

        groups.ShouldHaveSingleItem().Count.ShouldBe(3);
    }

    [Fact]
    public void sort_the_photos_by_when_they_were_taken()
    {
        var groups = EventGrouping.Group([Photo(5), Photo(0), Photo(1)], new EventRules(TimeSpan.FromHours(2), 50));

        groups.Select(group => group.Select(photo => photo.Taken.Hour)).ShouldBe([[12, 13], [17]]);
    }

    [Fact]
    public void measure_the_distance_between_two_places()
        => EventGrouping.Kilometres(51.5, -0.12, 48.86, 2.35).ShouldBe(343, 2);

    private static EventPhoto Photo(double hours, double? latitude = null, double? longitude = null)
        => new(Guid.NewGuid(), Noon.AddHours(hours), latitude, longitude, Guid.NewGuid().ToString(), null);
}
