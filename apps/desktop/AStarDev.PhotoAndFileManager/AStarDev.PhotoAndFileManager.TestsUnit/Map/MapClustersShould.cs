using AStarDev.PhotoAndFileManager.Map;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Map;

public sealed class MapClustersShould
{
    private static readonly MapPoint Malaga1 = Point(1, 36.7200, -4.4200);
    private static readonly MapPoint Malaga2 = Point(2, 36.7210, -4.4190);
    private static readonly MapPoint Seville = Point(3, 37.3890, -5.9845);
    private static readonly MapPoint Paris = Point(4, 48.8566, 2.3522);

    [Fact]
    public void put_points_close_together_in_one_cluster_with_its_count_at_their_centre()
    {
        var clusters = MapClusters.Group([Malaga1, Malaga2, Seville, Paris], cellMetres: 50_000);

        clusters.Select(cluster => cluster.Points.Count).Order().ShouldBe([1, 1, 2]);
        var malaga = clusters.Single(cluster => cluster.Points.Count == 2);
        malaga.Points.ShouldBe([Malaga1, Malaga2], ignoreOrder: true);
        var (x, y) = MapClusters.ToMercator(36.7205, -4.4195);
        malaga.X.ShouldBe(x, 1);
        malaga.Y.ShouldBe(y, 1);
    }

    [Fact]
    public void split_clusters_as_the_cells_shrink_on_zooming_in()
    {
        MapClusters.Group([Malaga1, Malaga2, Seville, Paris], cellMetres: 2_000_000).Count.ShouldBe(2);
        MapClusters.Group([Malaga1, Malaga2, Seville, Paris], cellMetres: 50).Count.ShouldBe(4);
    }

    [Fact]
    public void place_known_positions_in_web_mercator_metres()
    {
        var (east, north) = MapClusters.ToMercator(0, 0);
        east.ShouldBe(0, 0.001);
        north.ShouldBe(0, 0.001);
        var (x, y) = MapClusters.ToMercator(51.5007, -0.1246);
        x.ShouldBe(-13_870.4, 1);
        y.ShouldBe(6_710_344.3, 1);
    }

    private static MapPoint Point(int number, double latitude, double longitude) => new(new Guid($"00000000-0000-0000-0000-{number:D12}"), latitude, longitude, null);
}
