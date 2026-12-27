using AStarDev.PhotoAndFileManager.Duplicates;
using AStarDev.PhotoAndFileManager.PhotoIndex;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Duplicates;

public sealed class KeeperRulesShould
{
    private static readonly DateTime Noon = new(2024, 6, 1, 12, 0, 0);

    [Fact]
    public void keep_the_highest_resolution_first()
    {
        var small = Photo(1, width: 1000, height: 750, size: 900);
        var large = Photo(2, width: 4000, height: 3000, size: 100);

        KeeperRules.Suggest([small, large]).ShouldBe(new KeeperSuggestion(large, KeeperReason.HighestResolution));
    }

    [Fact]
    public void then_keep_the_photo_with_its_original_date_taken()
    {
        var estimated = Photo(1, estimated: true, size: 900);
        var original = Photo(2, estimated: false, size: 100);

        KeeperRules.Suggest([estimated, original]).ShouldBe(new KeeperSuggestion(original, KeeperReason.OriginalDate));
    }

    [Fact]
    public void then_keep_the_largest_file()
    {
        var compressed = Photo(1, size: 100, path: "/p/a.jpg");
        var larger = Photo(2, size: 900, path: "/p/Downloads/a.jpg");

        KeeperRules.Suggest([compressed, larger]).ShouldBe(new KeeperSuggestion(larger, KeeperReason.LargestFile));
    }

    [Theory]
    [InlineData("Downloads")]
    [InlineData("whatsapp")]
    [InlineData("WALLPAPERS")]
    [InlineData("Screenshots")]
    [InlineData("Telegram")]
    [InlineData("Messenger")]
    public void then_keep_the_photo_outside_a_downloads_style_folder_on_any_path_segment(string folder)
    {
        var downloaded = Photo(1, path: $"/home/ada/{folder}/2024/a.jpg", taken: Noon.AddDays(-1));
        var kept = Photo(2, path: "/home/ada/Pictures/a-much-longer-name.jpg", taken: Noon);

        KeeperRules.Suggest([downloaded, kept]).ShouldBe(new KeeperSuggestion(kept, KeeperReason.NotInDownloadsFolder));
    }

    [Fact]
    public void not_count_a_folder_that_only_contains_a_downloads_style_name_or_the_file_name()
    {
        var first = Photo(1, path: "/home/ada/MyDownloads/Downloads.jpg", taken: Noon);
        var second = Photo(2, path: "/home/ada/Pictures/b.jpg", taken: Noon.AddDays(1));

        KeeperRules.Suggest([first, second]).ShouldBe(new KeeperSuggestion(first, KeeperReason.EarliestTaken));
    }

    [Fact]
    public void then_keep_the_earliest_taken_with_undated_photos_last()
    {
        var undated = Photo(1, undated: true, path: "/p/a.jpg");
        var later = Photo(2, taken: Noon.AddHours(1), path: "/p/b.jpg");
        var earlier = Photo(3, taken: Noon, path: "/p/long/c.jpg");

        KeeperRules.Suggest([undated, later, earlier]).ShouldBe(new KeeperSuggestion(earlier, KeeperReason.EarliestTaken));
    }

    [Fact]
    public void then_keep_the_shortest_path()
    {
        var deep = Photo(1, path: "/p/a/b/c.jpg");
        var shallow = Photo(2, path: "/p/z.jpg");

        KeeperRules.Suggest([deep, shallow]).ShouldBe(new KeeperSuggestion(shallow, KeeperReason.ShortestPath));
    }

    [Fact]
    public void then_keep_the_first_path_in_ordinal_order_when_everything_else_ties()
    {
        var second = Photo(1, path: "/p/b.jpg");
        var first = Photo(2, path: "/p/a.jpg");

        KeeperRules.Suggest([second, first]).ShouldBe(new KeeperSuggestion(first, KeeperReason.FirstPath));
    }

    [Fact]
    public void apply_the_rules_in_order_so_an_earlier_rule_outweighs_every_later_one()
    {
        // Each photo wins every rule after the one it loses, so only the order decides.
        var sharpest = Photo(1, width: 100, height: 100, estimated: true, size: 1, path: "/p/Downloads/very/long/path/a.jpg", taken: Noon.AddDays(9));
        var resolution = Photo(2, width: 200, height: 200, estimated: true, size: 1, path: "/p/Downloads/very/long/path/b.jpg", taken: Noon.AddDays(9));
        var date = Photo(3, width: 100, height: 100, estimated: false, size: 1, path: "/p/Downloads/very/long/path/c.jpg", taken: Noon.AddDays(9));
        var size = Photo(4, width: 100, height: 100, estimated: true, size: 50, path: "/p/Downloads/very/long/path/d.jpg", taken: Noon.AddDays(9));
        var folder = Photo(5, width: 100, height: 100, estimated: true, size: 1, path: "/p/Pictures/very/long/path/e.jpg", taken: Noon.AddDays(9));
        var taken = Photo(6, width: 100, height: 100, estimated: true, size: 1, path: "/p/Downloads/very/long/path/f.jpg", taken: Noon);
        var shortest = Photo(7, width: 100, height: 100, estimated: true, size: 1, path: "/p/Downloads/g.jpg", taken: Noon.AddDays(9));
        var last = Photo(8, width: 100, height: 100, estimated: true, size: 1, path: "/p/Downloads/very/long/path/h.jpg", taken: Noon.AddDays(9));
        List<Photo> photos = [sharpest, resolution, date, size, folder, taken, shortest, last];
        var sharpness = photos.ToDictionary(photo => photo.ItemId, photo => photo == sharpest ? 99d : 1d);

        var expected = new List<(Photo, KeeperReason)>
        {
            (sharpest, KeeperReason.Sharpest), (resolution, KeeperReason.HighestResolution), (date, KeeperReason.OriginalDate), (size, KeeperReason.LargestFile),
            (folder, KeeperReason.NotInDownloadsFolder), (taken, KeeperReason.EarliestTaken), (shortest, KeeperReason.ShortestPath)
        };
        var suggested = new List<(Photo, KeeperReason)> { Pair(KeeperRules.Suggest(photos, sharpness)) };
        for (var removed = 0; removed < photos.Count - 2; removed++) suggested.Add(Pair(KeeperRules.Suggest(photos[(removed + 1)..])));

        suggested.ShouldBe(expected);
    }

    [Fact]
    public void keep_the_sharpest_shot_of_a_burst_over_a_higher_resolution_one()
    {
        var blurred = Photo(1, width: 4000, height: 3000);
        var sharp = Photo(2, width: 2000, height: 1500);

        KeeperRules.Suggest([blurred, sharp], new Dictionary<Guid, double> { [blurred.ItemId] = 12.5, [sharp.ItemId] = 480.25 })
            .ShouldBe(new KeeperSuggestion(sharp, KeeperReason.Sharpest));
    }

    [Fact]
    public void rank_a_shot_whose_sharpness_is_unknown_below_any_measured_one_and_fall_back_to_the_rules_on_a_tie()
    {
        var unknown = Photo(1, width: 4000, height: 3000);
        var measured = Photo(2, width: 2000, height: 1500);
        var tied = Photo(3, width: 3000, height: 2000);

        KeeperRules.Suggest([unknown, measured], new Dictionary<Guid, double> { [measured.ItemId] = 0 }).ShouldBe(new KeeperSuggestion(measured, KeeperReason.Sharpest));
        KeeperRules.Suggest([measured, tied], new Dictionary<Guid, double> { [measured.ItemId] = 7, [tied.ItemId] = 7 }).ShouldBe(new KeeperSuggestion(tied, KeeperReason.HighestResolution));
    }

    private static (Photo, KeeperReason) Pair(KeeperSuggestion suggestion) => (suggestion.Keeper, suggestion.Reason);

    private static Photo Photo(int number, int width = 100, int height = 100, bool estimated = false, long size = 10, string? path = null, DateTime? taken = null, bool undated = false)
        => new()
        {
            ItemId = Guid.Parse($"00000000-0000-0000-0000-{number:D12}"), Width = width, Height = height, DateTakenEstimated = estimated, Size = size,
            LocalPath = path ?? $"/p/{number}.jpg", RelativePath = $"{number}.jpg", DateTaken = undated ? null : taken ?? Noon
        };
}
