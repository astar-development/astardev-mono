using System.Text.Json;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Duplicates;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Duplicates;

public sealed class DuplicateRemovalListShould : IDisposable
{
    private static readonly Guid Ada = Guid.Parse("00000000-0000-0000-0000-00000000000a");

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly string folder = Directory.CreateTempSubdirectory("removal-list-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void write_one_csv_row_per_photo_to_remove_under_a_header()
    {
        var list = new RemovalList([new RemovalEntry("/home/ada/Downloads/a.jpg", "Ada", 2_500_000, nameof(DuplicateKind.Exact), "/home/ada/Pictures/a.jpg", nameof(KeeperReason.NotInDownloadsFolder))]);

        list.ToCsv().ShouldBe("Path,Account,Size,SetType,KeeperPath,Reason\r\n/home/ada/Downloads/a.jpg,Ada,2500000,Exact,/home/ada/Pictures/a.jpg,NotInDownloadsFolder\r\n");
    }

    [Fact]
    public void quote_csv_fields_with_commas_quotes_or_line_breaks_and_double_their_quotes()
    {
        var list = new RemovalList([new RemovalEntry("/p/Smith, \"Jo\".jpg", "Ada, \"home\"", 1, nameof(DuplicateKind.Burst), "/p/line\nbreak.jpg", nameof(KeeperReason.Sharpest))]);

        list.ToCsv().ShouldBe("Path,Account,Size,SetType,KeeperPath,Reason\r\n\"/p/Smith, \"\"Jo\"\".jpg\",\"Ada, \"\"home\"\"\",1,Burst,\"/p/line\nbreak.jpg\",Sharpest\r\n");
    }

    [Fact]
    public void write_the_same_fields_as_json()
    {
        var list = new RemovalList([new RemovalEntry("/p/\"a\".jpg", "Ada", 100, nameof(DuplicateKind.Similar), "/p/b.jpg", nameof(KeeperReason.ChosenByUser))]);

        using var json = JsonDocument.Parse(list.ToJson());

        var entry = json.RootElement.EnumerateArray().ShouldHaveSingleItem();
        (entry.GetProperty("path").GetString(), entry.GetProperty("account").GetString(), entry.GetProperty("size").GetInt64(), entry.GetProperty("setType").GetString(),
            entry.GetProperty("keeperPath").GetString(), entry.GetProperty("reason").GetString()).ShouldBe(("/p/\"a\".jpg", "Ada", 100L, "Similar", "/p/b.jpg", "ChosenByUser"));
    }

    [Fact]
    public void write_only_the_header_or_an_empty_array_when_there_is_nothing_to_remove()
    {
        var empty = new RemovalList([]);

        (empty.ToCsv(), empty.ToJson(), empty.Files, empty.Bytes).ShouldBe(("Path,Account,Size,SetType,KeeperPath,Reason\r\n", "[]", 0, 0L));
    }

    [Fact]
    public void list_every_photo_but_the_keeper_of_each_set_and_total_them()
    {
        var (keeper, copy, other) = (Photo("/p/keep.jpg", 300), Photo("/p/Downloads/keep.jpg", 300), Photo("/p/other.jpg", 200));

        var list = RemovalList.From([Set(DuplicateKind.Exact, keeper, KeeperReason.NotInDownloadsFolder, copy, keeper, other)]);

        list.Entries.ShouldBe([
            new RemovalEntry("/p/Downloads/keep.jpg", "Ada", 300, nameof(DuplicateKind.Exact), "/p/keep.jpg", nameof(KeeperReason.NotInDownloadsFolder)),
            new RemovalEntry("/p/other.jpg", "Ada", 200, nameof(DuplicateKind.Exact), "/p/keep.jpg", nameof(KeeperReason.NotInDownloadsFolder))
        ]);
        (list.Files, list.Bytes).ShouldBe((2, 500L));
    }

    [Fact]
    public void never_list_a_photo_that_another_set_keeps_nor_a_photo_twice_nor_a_set_marked_not_duplicates()
    {
        var (a, b, c, d) = (Photo("/p/a.jpg", 100), Photo("/p/b.jpg", 100), Photo("/p/c.jpg", 50), Photo("/p/d.jpg", 10));

        var list = RemovalList.From([
            Set(DuplicateKind.Exact, a, KeeperReason.ShortestPath, a, b),
            Set(DuplicateKind.Similar, c, KeeperReason.LargestFile, a, b, c),
            Set(DuplicateKind.Burst, d, KeeperReason.Sharpest, c, d) with { NotDuplicates = true }
        ]);

        list.Entries.Select(entry => (entry.Path, entry.SetType)).ShouldBe([("/p/b.jpg", nameof(DuplicateKind.Exact))]);
    }

    [Fact]
    public async Task read_every_kind_of_set_the_review_lists_leaving_out_sets_marked_not_duplicates()
    {
        _ = await SeedAsync("/home/ada/Pictures/a.jpg", 400, "a");
        _ = await SeedAsync("/home/ada/Downloads/a.jpg", 400, "a");
        _ = await SeedAsync("/home/ada/Pictures/b.jpg", 100, "b");
        _ = await SeedAsync("/home/ada/Downloads/b.jpg", 100, "b");
        var review = await ReviewAsync();
        var dismissed = (await review.PageAsync(DuplicateKind.Exact, new ReviewFilter(), null, 10, Token)).ShouldBeOfType<Ok<IReadOnlyList<ReviewSet>, string>>().Value[1];
        _ = await review.MarkNotDuplicatesAsync(dismissed, true, Token);

        var list = (await RemovalList.ReadAsync(review, Token)).ShouldBeOfType<Ok<RemovalList, string>>().Value;

        list.Entries.ShouldBe([new RemovalEntry("/home/ada/Downloads/a.jpg", "Ada", 400, nameof(DuplicateKind.Exact), "/home/ada/Pictures/a.jpg", nameof(KeeperReason.NotInDownloadsFolder))]);
    }

    [Fact]
    public async Task save_csv_or_json_by_the_files_extension()
    {
        var list = new RemovalList([new RemovalEntry("/p/a.jpg", "Ada", 1, nameof(DuplicateKind.Exact), "/p/b.jpg", nameof(KeeperReason.FirstPath))]);
        var (csv, json) = (Path.Combine(folder, "list.csv"), Path.Combine(folder, "list.JSON"));

        (await list.SaveAsync(csv, Token)).ShouldBeOfType<Ok<Unit, string>>();
        (await list.SaveAsync(json, Token)).ShouldBeOfType<Ok<Unit, string>>();

        (await File.ReadAllTextAsync(csv, Token)).ShouldBe(list.ToCsv());
        (await File.ReadAllTextAsync(json, Token)).ShouldBe(list.ToJson());
    }

    [Fact]
    public async Task say_why_the_list_could_not_be_saved()
        => (await new RemovalList([]).SaveAsync(Path.Combine(folder, "missing", "list.csv"), Token)).ShouldBeOfType<Fail<Unit, string>>().Error.ShouldContain("missing");

    public void Dispose()
    {
        temporary.Dispose();
        Directory.Delete(folder, true);
    }

    private static Photo Photo(string path, long size, string? hash = null)
        => new() { ItemId = Guid.NewGuid(), AccountId = Ada, AccountName = "Ada", RelativePath = System.IO.Path.GetFileName(path), LocalPath = path, Size = size, LocalHash = hash };

    private static ReviewSet Set(DuplicateKind kind, Photo keeper, KeeperReason reason, params Photo[] photos)
        => new(kind, kind.ToString(), 0, photos, new KeeperSuggestion(keeper, reason), keeper, reason, false, kind);

    private async Task<DuplicateReview> ReviewAsync()
    {
        var database = await temporary.MigratedAsync();

        return new DuplicateReview(database, new ExactDuplicates(database), new SimilarPhotos(database));
    }

    private async Task<Photo> SeedAsync(string localPath, long size, string hash)
    {
        var database = await temporary.MigratedAsync();
        var photo = Photo(localPath, size, hash);
        await using var context = database.CreateContext();
        _ = context.Photos.Add(photo);
        _ = await context.SaveChangesAsync(Token);

        return photo;
    }
}
