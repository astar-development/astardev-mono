using System.Globalization;
using AStarDev.CloudSync.IPC;
using AStarDev.PhotoAndFileManager.Dashboard;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Photos;
using AStarDev.PhotoAndFileManager.Search;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Avalonia;
using Avalonia.Media;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Search;

public sealed class PhotoSearchViewModelShould : IDisposable
{
    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);
    private static readonly Guid Work = Guid.NewGuid();
    private static readonly Guid Beach = Guid.NewGuid();
    private static readonly Guid Lake = Guid.NewGuid();
    private static readonly Guid Holiday = Guid.NewGuid();

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly FakeSearch fake = new();
    private readonly OpenedFolders folders = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task offer_every_account_and_one_dropdown_of_terms_per_category_with_any_first()
    {
        var search = await OpenedAsync();

        search.Accounts.Select(account => account.Name).ShouldBe(["All accounts", "work@example.com"]);
        search.SelectedAccount.ShouldBe(search.Accounts[0]);
        var place = search.Categories.ShouldHaveSingleItem();
        place.Name.ShouldBe("Place");
        place.Terms.Select(term => term.Text).ShouldBe(["Any", "beach (3)", "lake (1)"]);
        place.SelectedTerm.ShouldBe(place.Terms[0]);
        search.ImagesOnly.ShouldBeTrue();
    }

    [Fact]
    public async Task send_every_filter_with_images_only_by_default()
    {
        var search = await OpenedAsync();
        search.NameFilter = "  spain beach ";
        search.TermFilter = " sea ";
        search.IncludeFolders = true;
        search.TermInsideWords = true;
        search.SelectedAccount = search.Accounts[1];
        search.Categories[0].SelectedTerm = search.Categories[0].Terms[1];

        await search.SearchCommand.ExecuteAsync(null);

        var (asked, skip) = fake.Asked.ShouldHaveSingleItem();
        (asked.Name, asked.Term, asked.IncludeFolders, asked.TermInsideWords, asked.AccountId, asked.PhotosOnly, skip).ShouldBe(("spain beach", "sea", true, true, (Guid?)Work, true, 0));
        asked.TermIds.ShouldBe([Beach]);

        search.ImagesOnly = false;
        await search.SearchCommand.ExecuteAsync(null);

        fake.Asked[^1].Criteria.PhotosOnly.ShouldBeFalse();
    }

    [Fact]
    public async Task survive_an_order_changed_again_before_the_first_change_has_finished()
    {
        await SeedAsync(new Photo { ItemId = Id(1), AccountName = "work@example.com", RelativePath = "a/1.jpg", LocalPath = "/p/a/1.jpg" });
        var search = await OpenedAsync(source: new SlowSearch(new IndexFileSearch(temporary.Database, English)));
        await search.SearchCommand.ExecuteAsync(null);

        var first = search.ReorderCommand.ExecuteAsync(null);
        var second = search.ReorderCommand.ExecuteAsync(null);
        await Task.WhenAll(first, second);

        search.Photos.Count.ShouldBe(1);
    }

    [Fact]
    public async Task show_results_as_tiles_and_page_on()
    {
        foreach (var number in Enumerable.Range(1, 150)) fake.Results.Add(Result(number));
        var search = await OpenedAsync(pageSize: 100);

        await search.SearchCommand.ExecuteAsync(null);

        search.Photos.Count.ShouldBe(100);
        (search.Photos[1].Photo.RelativePath, search.Photos[1].Photo.LocalPath, search.Photos[1].Photo.AccountName).ShouldBe(("a/2.jpg", "/p/a/2.jpg", "work@example.com"));
        search.SummaryText.ShouldBe("Matches: 150");
        search.HasMore.ShouldBeTrue();

        await search.LoadMoreCommand.ExecuteAsync(null);

        fake.Asked[^1].Skip.ShouldBe(100);
        (search.Photos.Count, search.HasMore).ShouldBe((150, false));
    }

    [Fact]
    public async Task say_when_nothing_matches()
    {
        var search = await OpenedAsync();

        await search.SearchCommand.ExecuteAsync(null);

        (search.Photos.Count, search.MessageText).ShouldBe((0, "No files match."));
    }

    [Fact]
    public async Task say_why_a_search_failed_and_keep_the_photos_shown()
    {
        fake.Results.Add(Result(1));
        var search = await OpenedAsync();
        await search.SearchCommand.ExecuteAsync(null);
        fake.Failure = "The search failed: disk full";

        await search.SearchCommand.ExecuteAsync(null);

        search.MessageText.ShouldBe("The search failed: disk full");
        search.Photos.Count.ShouldBe(1);
    }

    [Fact]
    public async Task star_a_found_photo()
    {
        fake.Results.Add(Result(1));
        var search = await OpenedAsync();
        await search.SearchCommand.ExecuteAsync(null);

        await search.ToggleFavouriteCommand.ExecuteAsync(search.Photos[0]);

        search.Photos[0].IsFavourite.ShouldBeTrue();
        (await new PhotoMarkStore(temporary.Database).FavouritesAsync(Token)).ShouldBeOfType<AStarDev.FunctionalParadigm.Ok<IReadOnlySet<Guid>, string>>().Value.ShouldContain(Id(1));
    }

    [Fact]
    public async Task send_the_sizes_in_bytes_and_whole_modified_days_with_both_ends_included()
    {
        var search = await OpenedAsync();
        (search.SmallestSize, search.SmallestUnit, search.LargestSize, search.LargestUnit) = ("1.5", SearchSizeUnit.KB, " 2 ", SearchSizeUnit.MB);
        (search.ModifiedFrom, search.ModifiedTo) = (new DateTime(2024, 6, 1), new DateTime(2024, 6, 2));

        await search.SearchCommand.ExecuteAsync(null);

        var asked = fake.Asked.ShouldHaveSingleItem().Criteria;
        (asked.SmallestSize, asked.LargestSize).ShouldBe((1_500, 2_000_000));
        (asked.ModifiedFrom, asked.ModifiedBefore).ShouldBe((new DateTimeOffset(new DateTime(2024, 6, 1)), new DateTimeOffset(new DateTime(2024, 6, 3))));
    }

    [Theory]
    [InlineData("big", "")]
    [InlineData("", "-1")]
    [InlineData("1,5", "")]
    [InlineData("99999999999999999999", "")]
    public async Task refuse_a_size_that_is_not_a_usable_number(string smallest, string largest)
    {
        var search = await OpenedAsync();
        (search.SmallestSize, search.LargestSize) = (smallest, largest);

        await search.SearchCommand.ExecuteAsync(null);

        fake.Asked.ShouldBeEmpty();
        search.MessageText.ShouldBe("Enter each size as a number of zero or more.");
    }

    [Fact]
    public async Task order_the_files_already_found_again_when_the_order_changes()
    {
        fake.Results.Add(Result(1));
        var search = await OpenedAsync();
        search.Orders.Select(order => order.Text).ShouldBe(["Name", "Size", "Modified date", "Category"]);

        search.SelectedOrder = search.Orders[1];
        fake.Asked.ShouldBeEmpty();

        search.NameFilter = "lake";
        await search.SearchCommand.ExecuteAsync(null);
        search.NameFilter = "typed but not searched";
        search.Descending = true;
        await search.ReorderCommand.ExecutionTask!;

        fake.Asked.Select(asked => (asked.Criteria.Name, asked.Criteria.Sort, asked.Criteria.Descending)).ShouldBe([("lake", FileSearchSort.Size, false), ("lake", FileSearchSort.Size, true)]);
        search.Photos.Count.ShouldBe(1);
    }

    [Fact]
    public async Task describe_each_file_and_show_another_file_by_its_type()
    {
        await SeedAsync(
            new Photo { ItemId = Id(1), AccountName = "ada", RelativePath = "docs/plan.pdf", LocalPath = "/p/docs/plan.pdf", Size = 1_500, Kind = FileKind.Other },
            new Photo { ItemId = Id(2), AccountName = "ada", RelativePath = "docs/README", Size = 1, Kind = FileKind.Other },
            new Photo { ItemId = Id(3), AccountName = "ada", RelativePath = "docs/scan.jpg", LocalPath = "/p/docs/scan.jpg", Size = 1 });
        var search = await OpenedAsync(source: new IndexFileSearch(temporary.Database, English));
        search.ImagesOnly = false;

        await search.SearchCommand.ExecuteAsync(null);

        search.Photos.Select(tile => (tile.Name, tile.OtherType)).ShouldBe([("plan.pdf", "PDF"), ("README", "(no extension)"), ("scan.jpg", null)]);
        search.Photos[0].Caption.ShouldBe("plan.pdf\ndocs/plan.pdf\n1.5 KB · ada");
        search.SummaryText.ShouldBe("Matches: 3");
    }

    [Fact]
    public async Task open_the_folder_of_another_file_and_keep_it_out_of_the_viewer()
    {
        await SeedAsync(
            new Photo { ItemId = Id(1), RelativePath = "a.jpg", LocalPath = "/p/a.jpg" },
            new Photo { ItemId = Id(2), RelativePath = "docs/b.pdf", LocalPath = "/p/docs/b.pdf", Kind = FileKind.Other },
            new Photo { ItemId = Id(3), RelativePath = "c.jpg", LocalPath = "/p/c.jpg" },
            new Photo { ItemId = Id(4), RelativePath = "d.pdf", Kind = FileKind.Other });
        var search = await OpenedAsync(source: new IndexFileSearch(temporary.Database, English));
        search.ImagesOnly = false;
        await search.SearchCommand.ExecuteAsync(null);

        search.OpenCommand.Execute(search.Photos[1]);

        (search.IsViewerOpen, search.MessageText).ShouldBe((false, string.Empty));
        folders.Opened.ShouldBe(["/p/docs"]);

        search.OpenCommand.Execute(search.Photos[3]);

        search.MessageText.ShouldBe("This file is not on this computer, so its folder cannot be opened.");

        search.OpenCommand.Execute(search.Photos[0]);
        await search.NextCommand.ExecuteAsync(null);

        search.ViewedPhoto.ShouldBe(search.Photos[2]);
        search.NextCommand.CanExecute(null).ShouldBeFalse();
        folders.Opened.Count.ShouldBe(1);
    }

    public void Dispose() => temporary.Dispose();

    private static Guid Id(int number) => Guid.Parse($"00000000-0000-0000-0000-{number:D12}");

    private static FoundFile Result(int number)
        => new(new Photo { ItemId = Id(number), RelativePath = $"a/{number}.jpg", Size = 10, AccountName = "work@example.com", LocalPath = $"/p/a/{number}.jpg" }, null, ["Place"]);

    private async Task SeedAsync(params Photo[] photos)
    {
        _ = await temporary.MigratedAsync();
        await using var context = temporary.Database.CreateContext();
        context.Photos.AddRange(photos);
        _ = await context.SaveChangesAsync(Token);
    }

    private async Task<PhotoSearchViewModel> OpenedAsync(int pageSize = PhotoSearchViewModel.DefaultPageSize, IFileSearch? source = null)
    {
        fake.Options = new SearchOptions([new AccountOption(Work, "work@example.com")], [new SearchCategoryView(Holiday, "Place", [new SearchTermView(Beach, "beach", 3), new SearchTermView(Lake, "lake", 1)])]);
        var thumbnails = new ThumbnailCache(Path.Combine(Path.GetTempPath(), $"thumbs-{Guid.NewGuid():N}"), long.MaxValue, TimeProvider.System);
        var search = new PhotoSearchViewModel(source ?? fake, new PhotoMarkStore(temporary.Database), thumbnails, folders, English, CultureInfo.GetCultureInfo("en-GB"),
            _ => new FakeImage(), action => action(), pageSize);
        await search.StartCommand.ExecuteAsync(null);

        return search;
    }

    private sealed class SlowSearch(IFileSearch search) : IFileSearch
    {
        public Task<AStarDev.FunctionalParadigm.Result<SearchOptions, string>> OptionsAsync(CancellationToken cancellationToken) => search.OptionsAsync(cancellationToken);

        public async Task<AStarDev.FunctionalParadigm.Result<FileSearchPage, string>> SearchAsync(FileSearchCriteria criteria, int skip, int take, CancellationToken cancellationToken)
        {
            await Task.Delay(100, cancellationToken);

            return await search.SearchAsync(criteria, skip, take, cancellationToken);
        }
    }

    private sealed class OpenedFolders : IFolderOpener
    {
        public List<string> Opened { get; } = [];

        public AStarDev.FunctionalParadigm.Result<AStarDev.FunctionalParadigm.Unit, string> Open(string folder)
        {
            Opened.Add(folder);

            return AStarDev.FunctionalParadigm.Unit.Instance;
        }
    }

    private sealed class FakeImage : IImage
    {
        public Size Size => new(1, 1);

        public void Draw(DrawingContext context, Rect sourceRect, Rect destRect)
        {
        }
    }
}
