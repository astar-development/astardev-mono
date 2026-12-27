using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Search;
using AStarDev.PhotoAndFileManager.TestsUnit.Classification;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Search;

public sealed class IndexFileSearchShould : IDisposable
{
    private const string PreviousMigration = "20261227115758_AddClassification";

    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);
    private static readonly Guid Ada = Guid.NewGuid();
    private static readonly Guid Bob = Guid.NewGuid();
    private static readonly DateTimeOffset Day = new(2024, 6, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly ClassificationFixture fixture = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task return_each_file_with_its_path_size_account_categories_and_mark()
    {
        var place = await fixture.AddCategoryAsync("Place");
        var colour = await fixture.AddCategoryAsync("Colour");
        var file = await AddAsync("Trips/a.jpg", size: 7);
        await TagAsync(file, (await fixture.AddTermAsync("york", place.Id)).Id, (await fixture.AddTermAsync("red", colour.Id)).Id);
        _ = (await new PhotoMarkStore(fixture.Database).SetFavouriteAsync(file, true, Token)).ShouldBeOfType<Ok<Unit, string>>();

        var page = await SearchAsync();

        var found = page.Files.ShouldHaveSingleItem();
        (found.Photo.RelativePath, found.Photo.Size, found.Photo.AccountName, found.Mark?.Favourite, page.Total).ShouldBe(("Trips/a.jpg", 7L, "ada@example.com", true, 1));
        found.Categories.ShouldBe(["Colour", "Place"]);
    }

    [Theory]
    [InlineData("REPORT", "Docs/Annual Report.jpg")]
    [InlineData("été", "ÉTÉ.jpg")]
    [InlineData("ete", "ÉTÉ.jpg")]
    [InlineData("100%", "100% done.jpg")]
    [InlineData("a_b", "a_b.jpg")]
    [InlineData("done 1000", "1000 done.jpg")]
    public async Task match_every_word_of_the_file_name_ignoring_case_and_accents_and_taking_every_character_literally(string name, string expected)
    {
        foreach (var path in new[] { "Docs/Annual Report.jpg", "report folder/other.jpg", "ÉTÉ.jpg", "100% done.jpg", "1000 done.jpg", "a_b.jpg", "axb.jpg" }) _ = await AddAsync(path);

        Paths(await SearchAsync(criteria => criteria with { Name = name })).ShouldBe([expected]);
    }

    [Fact]
    public async Task match_folder_names_only_when_asked()
    {
        _ = await AddAsync("2019 Spain/IMG_1.jpg");

        Paths(await SearchAsync(criteria => criteria with { Name = "spain img" })).ShouldBeEmpty();
        Paths(await SearchAsync(criteria => criteria with { Name = "spain img", IncludeFolders = true })).ShouldBe(["2019 Spain/IMG_1.jpg"]);
    }

    [Fact]
    public async Task find_documents_and_videos_only_when_photos_only_is_off()
    {
        foreach (var path in new[] { "report.pdf", "report.mp4", "report.jpg" }) _ = await AddAsync(path);

        Paths(await SearchAsync(criteria => criteria with { Name = "report" })).ShouldBe(["report.jpg"]);
        Paths(await SearchAsync(criteria => criteria with { Name = "report", PhotosOnly = false })).ShouldBe(["report.jpg", "report.mp4", "report.pdf"]);
    }

    [Theory]
    [InlineData(10L, null, new[] { "b.jpg", "c.jpg", "d.jpg" })]
    [InlineData(null, 20L, new[] { "a.jpg", "b.jpg", "c.jpg" })]
    [InlineData(10L, 20L, new[] { "b.jpg", "c.jpg" })]
    public async Task keep_the_smallest_and_largest_size_included(long? smallest, long? largest, string[] expected)
    {
        foreach (var (path, size) in new[] { ("a.jpg", 5L), ("b.jpg", 10L), ("c.jpg", 20L), ("d.jpg", 30L) }) _ = await AddAsync(path, size: size);

        Paths(await SearchAsync(criteria => criteria with { SmallestSize = smallest, LargestSize = largest })).ShouldBe(expected);
    }

    [Fact]
    public async Task bound_the_modified_time_from_on_or_after_to_before_whatever_the_offset_asked_with()
    {
        foreach (var (path, modified) in new[] { ("start.jpg", Day), ("end.jpg", Day.AddDays(1)), ("before.jpg", Day.AddSeconds(-1)) }) _ = await AddAsync(path, modified: modified);
        var offset = TimeSpan.FromHours(2);

        Paths(await SearchAsync(criteria => criteria with { ModifiedFrom = Day.ToOffset(offset), ModifiedBefore = Day.AddDays(1).ToOffset(offset) })).ShouldBe(["start.jpg"]);
    }

    [Fact]
    public async Task bound_the_date_taken_and_leave_out_files_without_one()
    {
        _ = await AddAsync("in.jpg", taken: new DateTime(2019, 12, 31, 23, 0, 0));
        _ = await AddAsync("after.jpg", taken: new DateTime(2020, 1, 1));
        _ = await AddAsync("unknown.jpg");

        Paths(await SearchAsync(criteria => criteria with { TakenFrom = new DateTime(2019, 1, 1), TakenBefore = new DateTime(2020, 1, 1) })).ShouldBe(["in.jpg"]);
        Paths(await SearchAsync(criteria => criteria with { TakenFrom = new DateTime(2020, 1, 1) })).ShouldBe(["after.jpg"]);
    }

    [Fact]
    public async Task match_any_chosen_term_of_a_category_and_every_category_through_active_terms_only()
    {
        var colour = await fixture.AddCategoryAsync("Colour");
        var place = await fixture.AddCategoryAsync("Place");
        var red = await fixture.AddTermAsync("red", colour.Id);
        var blue = await fixture.AddTermAsync("blue", colour.Id);
        var york = await fixture.AddTermAsync("york", place.Id);
        await TagAsync(await AddAsync("a.jpg"), red.Id, york.Id);
        await TagAsync(await AddAsync("b.jpg"), blue.Id);
        await TagAsync(await AddAsync("c.jpg"), blue.Id, york.Id);
        await TagAsync(await AddAsync("d.jpg"), york.Id);

        Paths(await SearchAsync(criteria => criteria with { TermIds = [red.Id, blue.Id, york.Id] })).ShouldBe(["a.jpg", "c.jpg"]);

        _ = ClassificationFixture.Ok(await fixture.Store.UpdateTermAsync(blue with { Status = TermStatus.Ignored }, Token));

        Paths(await SearchAsync(criteria => criteria with { TermIds = [red.Id, blue.Id, york.Id] })).ShouldBe(["a.jpg"]);
        Paths(await SearchAsync(criteria => criteria with { TermIds = [Guid.NewGuid()] })).ShouldBeEmpty();
    }

    [Fact]
    public async Task match_the_text_of_an_active_term_as_whole_words_unless_asked()
    {
        var weather = await fixture.AddCategoryAsync("Weather");
        await TagAsync(await AddAsync("a.jpg"), (await fixture.AddTermAsync("été storm", weather.Id)).Id);
        await TagAsync(await AddAsync("b.jpg"), (await fixture.AddTermAsync("stormy", weather.Id, status: TermStatus.Ignored)).Id);
        _ = await AddAsync("storm.jpg");

        Paths(await SearchAsync(criteria => criteria with { Term = "STORM" })).ShouldBe(["a.jpg"]);
        Paths(await SearchAsync(criteria => criteria with { Term = "ete" })).ShouldBe(["a.jpg"]);
        Paths(await SearchAsync(criteria => criteria with { Term = "stor" })).ShouldBeEmpty();
        Paths(await SearchAsync(criteria => criteria with { Term = "stor", TermInsideWords = true })).ShouldBe(["a.jpg"]);
    }

    [Fact]
    public async Task combine_every_filter_with_and()
    {
        var colour = await fixture.AddCategoryAsync("Colour");
        var red = await fixture.AddTermAsync("red", colour.Id);
        var taken = new DateTime(2020, 5, 5);
        foreach (var (path, account, size, modified, date, tagged) in new[]
        {
            ("match.jpg", Ada, 15L, Day, taken, true), ("other.jpg", Ada, 15L, Day, taken, true), ("match-account.jpg", Bob, 15L, Day, taken, true), ("match-size.jpg", Ada, 99L, Day, taken, true),
            ("match-modified.jpg", Ada, 15L, Day.AddYears(-1), taken, true), ("match-taken.jpg", Ada, 15L, Day, taken.AddYears(-1), true), ("match-term.jpg", Ada, 15L, Day, taken, false), ("match.pdf", Ada, 15L, Day, taken, true)
        })
        {
            var file = await AddAsync(path, account, size, modified, date);
            if (tagged) await TagAsync(file, red.Id);
        }

        var page = await SearchAsync(criteria => criteria with
        {
            Name = "match", Term = "red", TermIds = [red.Id], AccountId = Ada, SmallestSize = 10, LargestSize = 20, ModifiedFrom = Day, ModifiedBefore = Day.AddDays(1), TakenFrom = taken, TakenBefore = taken.AddDays(1)
        });

        Paths(page).ShouldBe(["match.jpg"]);
    }

    [Theory]
    [InlineData(nameof(FileSearchSort.Name), false, new[] { "z/Apple.jpg", "a/banana.jpg", "m/Cherry.jpg", "date.jpg" })]
    [InlineData(nameof(FileSearchSort.Name), true, new[] { "date.jpg", "m/Cherry.jpg", "a/banana.jpg", "z/Apple.jpg" })]
    [InlineData(nameof(FileSearchSort.Size), false, new[] { "date.jpg", "m/Cherry.jpg", "a/banana.jpg", "z/Apple.jpg" })]
    [InlineData(nameof(FileSearchSort.Size), true, new[] { "z/Apple.jpg", "a/banana.jpg", "m/Cherry.jpg", "date.jpg" })]
    [InlineData(nameof(FileSearchSort.Modified), false, new[] { "a/banana.jpg", "date.jpg", "z/Apple.jpg", "m/Cherry.jpg" })]
    [InlineData(nameof(FileSearchSort.Modified), true, new[] { "m/Cherry.jpg", "z/Apple.jpg", "date.jpg", "a/banana.jpg" })]
    [InlineData(nameof(FileSearchSort.Category), false, new[] { "m/Cherry.jpg", "a/banana.jpg", "z/Apple.jpg", "date.jpg" })]
    [InlineData(nameof(FileSearchSort.Category), true, new[] { "a/banana.jpg", "m/Cherry.jpg", "date.jpg", "z/Apple.jpg" })]
    public async Task order_across_pages_with_uncategorised_files_last(string order, bool descending, string[] expected)
    {
        var sort = Enum.Parse<FileSearchSort>(order);
        var cat = await fixture.AddTermAsync("cat", (await fixture.AddCategoryAsync("Animal")).Id);
        var cage = await fixture.AddTermAsync("cage", (await fixture.AddCategoryAsync("zoo")).Id);
        _ = await AddAsync("z/Apple.jpg", size: 40, modified: Day.AddDays(3));
        await TagAsync(await AddAsync("a/banana.jpg", size: 30, modified: Day.AddDays(1)), cage.Id);
        await TagAsync(await AddAsync("m/Cherry.jpg", size: 20, modified: Day.AddDays(4)), cage.Id, cat.Id);
        _ = await AddAsync("date.jpg", size: 10, modified: Day.AddDays(2));

        var first = await SearchAsync(criteria => criteria with { Sort = sort, Descending = descending }, take: 2);
        var second = await SearchAsync(criteria => criteria with { Sort = sort, Descending = descending }, skip: first.NextSkip, take: 2);

        Paths(first).Concat(Paths(second)).ShouldBe(expected);
        (first.HasMore, second.HasMore, second.Total).ShouldBe((true, false, 4));
    }

    [Fact]
    public async Task follow_changes_to_files_tags_terms_and_categories()
    {
        var colour = await fixture.AddCategoryAsync("Colour");
        var other = await fixture.AddCategoryAsync("Other");
        var red = await fixture.AddTermAsync("red", colour.Id);
        var item = await AddAsync("old.jpg");
        await TagAsync(item, red.Id, (await fixture.AddTermAsync("zebra", other.Id)).Id);
        (await FirstCategoryAsync(item)).ShouldBe("Colour");

        await using (var context = fixture.Database.CreateContext())
        {
            var photo = await context.Photos.SingleAsync(row => row.ItemId == item, Token);
            (photo.RelativePath, photo.Size, photo.AccountId, photo.ModifiedUtc, photo.DateTaken) = ("folder/new.jpg", 9, Bob, Day.AddYears(1), new DateTime(2001, 1, 1));
            _ = await context.SaveChangesAsync(Token);
        }

        Paths(await SearchAsync(criteria => criteria with { Name = "new", AccountId = Bob, SmallestSize = 9, ModifiedFrom = Day.AddYears(1), TakenBefore = new DateTime(2001, 1, 2) })).ShouldBe(["folder/new.jpg"]);

        _ = ClassificationFixture.Ok(await fixture.Store.UpdateTermAsync(red with { Status = TermStatus.Ignored }, Token));
        (await FirstCategoryAsync(item)).ShouldBe("Other");
        _ = ClassificationFixture.Ok(await fixture.Store.UpdateTermAsync(red, Token));
        (await FirstCategoryAsync(item)).ShouldBe("Colour");
        _ = ClassificationFixture.Ok(await fixture.Store.RenameCategoryAsync(colour.Id, "Zinc", Token));
        (await FirstCategoryAsync(item)).ShouldBe("Other");
        _ = ClassificationFixture.Ok(await fixture.Store.RenameCategoryAsync(colour.Id, "Colour", Token));
        _ = ClassificationFixture.Ok(await fixture.Store.UpdateTermAsync(red with { CategoryId = other.Id }, Token));
        (await FirstCategoryAsync(item)).ShouldBe("Other");

        foreach (var term in ClassificationFixture.Ok(await fixture.Store.TermsAsync(Token))) _ = ClassificationFixture.Ok(await fixture.Store.RemoveTermAsync(term.Id, Token));
        (await FirstCategoryAsync(item)).ShouldBeNull();

        await using (var context = fixture.Database.CreateContext())
            _ = await context.Photos.Where(row => row.ItemId == item).ExecuteDeleteAsync(Token);
        (await SearchAsync()).Total.ShouldBe(0);
    }

    [Fact]
    public async Task find_files_indexed_before_the_search_table_existed()
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(fixture.Database.Path)!);
        var item = Guid.NewGuid();
        await using (var context = fixture.Database.CreateContext())
        {
            await context.GetService<IMigrator>().MigrateAsync(PreviousMigration, Token);
            await TestsUnit.PhotoIndex.TemporaryPhotoDatabase.InsertBeforeUpgradeAsync(context, item, "a/b/old.TXT", new() { ["Kind"] = "Other", ["Size"] = 12, ["AccountId"] = Ada.ToString().ToUpperInvariant() });
            var (category, term) = (Guid.NewGuid().ToString().ToUpperInvariant(), Guid.NewGuid().ToString().ToUpperInvariant());
            _ = await context.Database.ExecuteSqlAsync($"INSERT INTO Categories (Id, Name) VALUES ({category}, 'Colour')", Token);
            _ = await context.Database.ExecuteSqlAsync($"INSERT INTO Terms (Id, Text, CategoryId, Source, Status) VALUES ({term}, 'red', {category}, 'Seed', 'Active')", Token);
            _ = await context.Database.ExecuteSqlAsync($"INSERT INTO FileTags (ItemId, TermId, Origin) VALUES ({item.ToString().ToUpperInvariant()}, {term}, 'Automatic')", Token);
        }

        Paths(await SearchAsync(criteria => criteria with { Name = "old", PhotosOnly = false, AccountId = Ada, SmallestSize = 12, LargestSize = 12 })).ShouldBe(["a/b/old.TXT"]);
        (await FirstCategoryAsync(item)).ShouldBe("Colour");
        await using var after = fixture.Database.CreateContext();
        (await after.SearchableFiles.SingleAsync(Token)).Extension.ShouldBe("txt");
    }

    [Fact]
    public async Task offer_the_accounts_and_the_active_terms_on_files_with_their_counts()
    {
        var place = await fixture.AddCategoryAsync("Place");
        _ = await fixture.AddTermAsync("unused", (await fixture.AddCategoryAsync("Empty")).Id);
        var beach = await fixture.AddTermAsync("beach", place.Id);
        var gone = await fixture.AddTermAsync("gone", place.Id, status: TermStatus.Ignored);
        await TagAsync(await AddAsync("a.jpg", Bob), beach.Id, gone.Id);
        await TagAsync(await AddAsync("b.jpg", Ada), beach.Id);

        var options = (await Search().OptionsAsync(Token)).ShouldBeOfType<Ok<SearchOptions, string>>().Value;

        options.Accounts.Select(account => (account.Id, account.Name)).ShouldBe([(Ada, "ada@example.com"), (Bob, "bob@example.com")]);
        var category = options.Categories.ShouldHaveSingleItem();
        category.Name.ShouldBe("Place");
        category.Terms.ShouldBe([new SearchTermView(beach.Id, "beach", 2)]);
    }

    [Fact]
    public async Task say_why_the_index_could_not_be_read()
    {
        _ = await fixture.AddCategoryAsync("Place");
        await fixture.ExecuteAsync("DROP TABLE FileSearch");

        (await Search().SearchAsync(new FileSearchCriteria(), 0, 10, Token)).ShouldBeOfType<Fail<FileSearchPage, string>>().Error.ShouldStartWith("The search failed: ");
    }

    public void Dispose() => fixture.Dispose();

    private static IEnumerable<string> Paths(FileSearchPage page) => page.Files.Select(file => file.Photo.RelativePath);

    private IndexFileSearch Search() => new(fixture.Database, English);

    private async Task<FileSearchPage> SearchAsync(Func<FileSearchCriteria, FileSearchCriteria>? change = null, int skip = 0, int take = 100)
        => (await Search().SearchAsync((change ?? (criteria => criteria))(new FileSearchCriteria()), skip, take, Token)).ShouldBeOfType<Ok<FileSearchPage, string>>().Value;

    private async Task<string?> FirstCategoryAsync(Guid item)
    {
        await using var context = fixture.Database.CreateContext();
        var file = await context.SearchableFiles.AsNoTracking().SingleAsync(row => row.ItemId == item, Token);

        return file.Uncategorised ? null : file.Category;
    }

    private async Task<Guid> AddAsync(string path, Guid? account = null, long size = 1, DateTimeOffset? modified = null, DateTime? taken = null)
    {
        _ = (await fixture.Database.MigrateAsync(Token)).ShouldBeOfType<Ok<Unit, string>>();
        await using var context = fixture.Database.CreateContext();
        var owner = account ?? Ada;
        var photo = new Photo
        {
            ItemId = Guid.NewGuid(), AccountId = owner, AccountName = owner == Ada ? "ada@example.com" : "bob@example.com", RelativePath = path, Size = size, ModifiedUtc = modified ?? Day, FirstSeenUtc = Day, DateTaken = taken,
            Kind = Path.GetExtension(path) switch { ".jpg" => FileKind.Image, ".mp4" => FileKind.Video, _ => FileKind.Other }
        };
        _ = context.Photos.Add(photo);
        _ = await context.SaveChangesAsync(Token);

        return photo.ItemId;
    }

    private async Task TagAsync(Guid item, params Guid[] terms)
    {
        foreach (var term in terms) _ = ClassificationFixture.Ok(await fixture.Store.AddUserTagAsync(item, term, Token));
    }
}
