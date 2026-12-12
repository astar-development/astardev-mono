using System.Globalization;
using AStarDev.CloudSync.IPC;
using AStarDev.PhotoManager.Localisation;
using AStarDev.PhotoManager.PhotoIndex;
using AStarDev.PhotoManager.Photos;
using AStarDev.PhotoManager.Search;
using AStarDev.PhotoManager.TestsUnit.Daemon;
using AStarDev.PhotoManager.TestsUnit.PhotoIndex;
using Avalonia;
using Avalonia.Media;

namespace AStarDev.PhotoManager.TestsUnit.Search;

public sealed class PhotoSearchViewModelShould : IDisposable
{
    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);
    private static readonly Guid Work = Guid.NewGuid();
    private static readonly Guid Beach = Guid.NewGuid();
    private static readonly Guid Lake = Guid.NewGuid();
    private static readonly Guid Holiday = Guid.NewGuid();

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly FakeDaemon daemon = new();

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

        var asked = daemon.SearchAsked.ShouldHaveSingleItem();
        (asked.Name, asked.Term, asked.IncludeFolders, asked.TermInsideWords, asked.AccountId, asked.ImagesOnly, asked.Skip).ShouldBe(("spain beach", "sea", true, true, (Guid?)Work, true, 0));
        asked.TermIds.ShouldBe([Beach]);

        search.ImagesOnly = false;
        await search.SearchCommand.ExecuteAsync(null);

        daemon.SearchAsked[^1].ImagesOnly.ShouldBeFalse();
    }

    [Fact]
    public async Task show_results_as_tiles_from_the_photo_index_when_indexed_and_page_on()
    {
        await SeedAsync(new Photo { ItemId = Id(1), AccountName = "work@example.com", RelativePath = "a/1.jpg", LocalPath = "/p/a/1.jpg", DateTaken = new DateTime(2020, 1, 1) });
        foreach (var number in Enumerable.Range(1, 150)) daemon.SearchResults.Add(Result(number));
        var search = await OpenedAsync(pageSize: 100);

        await search.SearchCommand.ExecuteAsync(null);

        search.Photos.Count.ShouldBe(100);
        search.Photos[0].Photo.DateTaken.ShouldBe(new DateTime(2020, 1, 1));
        (search.Photos[1].Photo.RelativePath, search.Photos[1].Photo.LocalPath, search.Photos[1].Photo.AccountName).ShouldBe(("a/2.jpg", "/p/a/2.jpg", "work@example.com"));
        search.SummaryText.ShouldBe("Matches: 150");
        search.HasMore.ShouldBeTrue();

        await search.LoadMoreCommand.ExecuteAsync(null);

        daemon.SearchAsked[^1].Skip.ShouldBe(100);
        (search.Photos.Count, search.HasMore).ShouldBe((150, false));
    }

    [Fact]
    public async Task keep_only_photos_taken_in_the_date_range_reading_on_through_the_results()
    {
        await SeedAsync(
            new Photo { ItemId = Id(3), RelativePath = "a/3.jpg", DateTaken = new DateTime(2019, 6, 1) },
            new Photo { ItemId = Id(5), RelativePath = "a/5.jpg", DateTaken = new DateTime(2019, 12, 31, 23, 0, 0) },
            new Photo { ItemId = Id(6), RelativePath = "a/6.jpg", DateTaken = new DateTime(2020, 1, 1) });
        foreach (var number in Enumerable.Range(1, 6)) daemon.SearchResults.Add(Result(number));
        var search = await OpenedAsync(pageSize: 2);
        search.TakenFrom = new DateTime(2019, 1, 1);
        search.TakenTo = new DateTime(2019, 12, 31);

        await search.SearchCommand.ExecuteAsync(null);

        search.Photos.Select(tile => tile.ItemId).ShouldBe([Id(3), Id(5)]);
        daemon.SearchAsked.Select(asked => asked.Skip).ShouldBe([0, 2, 4]);
        search.HasMore.ShouldBeFalse();
        search.SummaryText.ShouldBe("Showing the matches taken on the chosen dates.");
    }

    [Fact]
    public async Task say_when_nothing_matches()
    {
        var search = await OpenedAsync();

        await search.SearchCommand.ExecuteAsync(null);

        (search.Photos.Count, search.MessageText).ShouldBe((0, "No photos match."));
    }

    [Fact]
    public async Task say_why_a_search_failed_and_keep_the_photos_shown()
    {
        daemon.SearchResults.Add(Result(1));
        var search = await OpenedAsync();
        await search.SearchCommand.ExecuteAsync(null);
        daemon.SearchFailure = "disk full";

        await search.SearchCommand.ExecuteAsync(null);

        search.MessageText.ShouldBe("The search failed: disk full");
        search.Photos.Count.ShouldBe(1);
    }

    [Fact]
    public async Task say_cloudsync_is_not_running_when_it_cannot_be_reached()
    {
        daemon.Reachable = false;
        var search = await OpenedAsync();

        await search.SearchCommand.ExecuteAsync(null);

        search.MessageText.ShouldStartWith("CloudSync is not running.");
    }

    [Fact]
    public async Task star_a_found_photo()
    {
        daemon.SearchResults.Add(Result(1));
        var search = await OpenedAsync();
        await search.SearchCommand.ExecuteAsync(null);

        await search.ToggleFavouriteCommand.ExecuteAsync(search.Photos[0]);

        search.Photos[0].IsFavourite.ShouldBeTrue();
        (await new PhotoMarkStore(temporary.Database).FavouritesAsync(Token)).ShouldBeOfType<AStarDev.FunctionalParadigm.Ok<IReadOnlySet<Guid>, string>>().Value.ShouldContain(Id(1));
    }

    public void Dispose() => temporary.Dispose();

    private static Guid Id(int number) => Guid.Parse($"00000000-0000-0000-0000-{number:D12}");

    private static FileSearchResultView Result(int number) => new(Id(number), $"a/{number}.jpg", 10, ["Place"], "work@example.com", $"/p/a/{number}.jpg", null);

    private async Task SeedAsync(params Photo[] photos)
    {
        _ = await temporary.MigratedAsync();
        await using var context = temporary.Database.CreateContext();
        context.Photos.AddRange(photos);
        _ = await context.SaveChangesAsync(Token);
    }

    private async Task<PhotoSearchViewModel> OpenedAsync(int pageSize = PhotoSearchViewModel.DefaultPageSize)
    {
        daemon.Accounts.Add(new AccountView(Work, "work@example.com", "OneDrive", AccountState.Connected));
        daemon.SearchCategories = new SearchCategoriesView([new SearchCategoryView(Holiday, "Place", [new SearchTermView(Beach, "beach", 3), new SearchTermView(Lake, "lake", 1)])]);
        var thumbnails = new ThumbnailCache(Path.Combine(Path.GetTempPath(), $"thumbs-{Guid.NewGuid():N}"), long.MaxValue, TimeProvider.System);
        var search = new PhotoSearchViewModel(() => daemon, temporary.Database, new PhotoMarkStore(temporary.Database), thumbnails, new NoFolders(), English, CultureInfo.GetCultureInfo("en-GB"),
            _ => new FakeImage(), action => action(), pageSize);
        await search.StartCommand.ExecuteAsync(null);

        return search;
    }

    private sealed class NoFolders : IFolderOpener
    {
        public AStarDev.FunctionalParadigm.Result<AStarDev.FunctionalParadigm.Unit, string> Open(string folder) => AStarDev.FunctionalParadigm.Unit.Instance;
    }

    private sealed class FakeImage : IImage
    {
        public Size Size => new(1, 1);

        public void Draw(DrawingContext context, Rect sourceRect, Rect destRect)
        {
        }
    }
}
