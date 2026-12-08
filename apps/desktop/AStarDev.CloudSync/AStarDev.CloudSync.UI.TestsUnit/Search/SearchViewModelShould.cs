using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.UI.Composition;
using AStarDev.CloudSync.UI.Search;
using AStarDev.CloudSync.UI.TestsUnit.TestSupport;
using AStarDev.FunctionalParadigm;
using Avalonia.Media;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AStarDev.CloudSync.UI.TestsUnit.Search;

public sealed class SearchViewModelShould
{
    private static readonly Guid Photo = Guid.NewGuid();
    private static readonly Guid Document = Guid.NewGuid();
    private static readonly Guid Storm = Guid.NewGuid();
    private static readonly Guid Lake = Guid.NewGuid();
    private static readonly Guid Pdf = Guid.NewGuid();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void be_the_search_screen()
    {
        using var fixture = Create(Client([]));

        fixture.Screen.Id.ShouldBe(ScreenId.Search);
        fixture.Screen.Title.ShouldBe("Search");
        ScreenIds.Primary.ShouldContain(ScreenId.Search);
    }

    [Fact]
    public async Task send_every_filter_with_sizes_in_bytes()
    {
        var asked = new List<SearchFiles>();
        using var fixture = Create(Client(asked));
        await fixture.Screen.OpenAsync(Token);
        fixture.Screen.NameFilter = " holiday ";
        fixture.Screen.TermFilter = " storm ";
        fixture.Screen.LargerThan = "1.5";
        fixture.Screen.LargerThanUnit = SearchSizeUnit.KiB;
        fixture.Screen.SmallerThan = "2";
        fixture.Screen.SmallerThanUnit = SearchSizeUnit.GiB;
        Term(fixture.Screen, Storm).IsSelected = true;

        await fixture.Screen.SearchCommand.ExecuteAsync(null);

        var query = asked[^1];
        (query.Name, query.LargerThan, query.SmallerThan, query.Skip, query.Take).ShouldBe(("holiday", 1536L, 2147483648L, 0, 100));
        query.TermIds.ShouldBe([Storm]);
        query.Term.ShouldBe("storm");
    }

    [Fact]
    public async Task show_one_dropdown_per_category_with_each_term_and_its_file_count()
    {
        using var fixture = Create(Client([]));

        await fixture.Screen.OpenAsync(Token);

        fixture.Screen.Categories.Select(category => category.Header).ShouldBe(["Document", "Photo"]);
        fixture.Screen.Categories[1].Terms.Select(term => term.Label).ShouldBe(["lake (1)", "storm (1,042)"]);
        fixture.Screen.CategoriesNote.ShouldBe("Only categories with files linked to their terms are shown.");

        Term(fixture.Screen, Storm).IsSelected = true;

        fixture.Screen.Categories[1].Header.ShouldBe("Photo (1 selected)");

        Term(fixture.Screen, Lake).IsSelected = true;

        fixture.Screen.Categories[1].Header.ShouldBe("Photo (2 selected)");
    }

    [Fact]
    public async Task match_any_chosen_term_of_a_category_and_every_category()
    {
        var asked = new List<SearchFiles>();
        using var fixture = Create(Client(asked));
        await fixture.Screen.OpenAsync(Token);
        Term(fixture.Screen, Storm).IsSelected = true;
        Term(fixture.Screen, Lake).IsSelected = true;
        Term(fixture.Screen, Pdf).IsSelected = true;

        await fixture.Screen.SearchCommand.ExecuteAsync(null);

        asked[^1].TermIds.ShouldBe([Pdf, Lake, Storm]);
    }

    [Fact]
    public async Task keep_the_chosen_terms_across_a_refresh_and_drop_a_term_that_is_gone()
    {
        var asked = new List<SearchFiles>();
        var client = Client(asked);
        using var fixture = Create(client);
        await fixture.Screen.OpenAsync(Token);
        Term(fixture.Screen, Storm).IsSelected = true;
        Term(fixture.Screen, Lake).IsSelected = true;
        await fixture.Screen.SearchCommand.ExecuteAsync(null);
        client.SearchCategoriesReply = new Ok<SearchCategoriesView, IpcError>(new SearchCategoriesView([new SearchCategoryView(Photo, "Photo", [new SearchTermView(Storm, "storm", 3)])]));

        await fixture.Screen.OpenAsync(Token);

        Term(fixture.Screen, Storm).IsSelected.ShouldBeTrue();
        fixture.Screen.Categories.ShouldHaveSingleItem().Header.ShouldBe("Photo (1 selected)");
        asked[^1].TermIds.ShouldBe([Storm]);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("-1")]
    [InlineData("99999999999999999999")]
    public async Task refuse_a_size_that_is_not_a_usable_number(string size)
    {
        var asked = new List<SearchFiles>();
        using var fixture = Create(Client(asked));
        fixture.Screen.SmallerThan = size;

        await fixture.Screen.SearchCommand.ExecuteAsync(null);

        asked.ShouldBeEmpty();
        fixture.Screen.ErrorMessage.ShouldNotBeNull();
    }

    [Fact]
    public async Task page_through_the_results_of_the_search_that_was_run()
    {
        var asked = new List<SearchFiles>();
        using var fixture = Create(Client(asked, total: 250));
        fixture.Screen.NameFilter = "a";
        await fixture.Screen.SearchCommand.ExecuteAsync(null);
        fixture.Screen.NameFilter = "typed but not searched";

        await fixture.Screen.NextPageCommand.ExecuteAsync(null);
        await fixture.Screen.NextPageCommand.ExecuteAsync(null);

        (asked[^1].Name, asked[^1].Skip).ShouldBe(("a", 200));
        fixture.Screen.CanGoNext.ShouldBeFalse();
        fixture.Screen.CanGoPrevious.ShouldBeTrue();

        await fixture.Screen.PreviousPageCommand.ExecuteAsync(null);

        asked[^1].Skip.ShouldBe(100);
    }

    [Fact]
    public async Task order_in_the_daemon_from_the_first_page_and_reverse_on_a_second_choice()
    {
        var asked = new List<SearchFiles>();
        using var fixture = Create(Client(asked, total: 250));
        await fixture.Screen.SearchCommand.ExecuteAsync(null);
        await fixture.Screen.NextPageCommand.ExecuteAsync(null);

        await fixture.Screen.SortBySizeCommand.ExecuteAsync(null);

        (asked[^1].Sort, asked[^1].Descending, asked[^1].Skip).ShouldBe((FileSearchOrder.Size, false, 0));

        await fixture.Screen.SortBySizeCommand.ExecuteAsync(null);

        asked[^1].Descending.ShouldBeTrue();

        await fixture.Screen.SortByCategoryCommand.ExecuteAsync(null);

        (asked[^1].Sort, asked[^1].Descending).ShouldBe((FileSearchOrder.Category, false));
    }

    [Fact]
    public async Task show_each_result_with_its_name_path_size_categories_and_account()
    {
        using var fixture = Create(Client([], files: [File("Docs/report.pdf", 1536, null, null, "Document", "Pdf")]));

        await fixture.Screen.SearchCommand.ExecuteAsync(null);

        var row = fixture.Screen.Results.ShouldHaveSingleItem();
        (row.Name, row.Path, row.SizeText, row.CategoriesText, row.AccountName).ShouldBe(("report.pdf", "Docs/report.pdf", "1.5 KiB", "Document, Pdf", "me@example.com"));
        fixture.Screen.IsEmpty.ShouldBeFalse();
    }

    [Fact]
    public async Task load_a_thumbnail_only_for_a_local_image_and_otherwise_name_the_term()
    {
        using var fixture = Create(Client([], files:
        [
            File("a/photo.JPG", 1, "/root/a/photo.JPG", "beach"),
            File("a/online.png", 1, null, "lake"),
            File("a/raw.heic", 1, "/root/a/raw.heic", null),
            File("a/doc.txt", 1, "/root/a/doc.txt", null)
        ]));

        await fixture.Screen.SearchCommand.ExecuteAsync(null);
        await fixture.Screen.ThumbnailsLoaded.WaitAsync(Token);

        fixture.Loader.Asked.ShouldBe(["/root/a/photo.JPG"]);
        fixture.Screen.Results.Select(row => row.HasThumbnail).ShouldBe([true, false, false, false]);
        fixture.Screen.Results.Select(row => row.TileText).ShouldBe(["beach", "lake", "File", "File"]);
    }

    [Fact]
    public async Task keep_the_placeholder_when_the_image_cannot_be_read()
    {
        using var fixture = Create(Client([], files: [File("broken.png", 1, "/root/broken.png", "beach")]));
        fixture.Loader.Reply = null;

        await fixture.Screen.SearchCommand.ExecuteAsync(null);
        await fixture.Screen.ThumbnailsLoaded.WaitAsync(Token);

        fixture.Screen.Results[0].HasThumbnail.ShouldBeFalse();
    }

    [Fact]
    public async Task remember_the_thumbnail_toggle_in_the_daemon()
    {
        var client = Client([], files: [File("photo.jpg", 1, "/root/photo.jpg", null)]);
        client.SettingsReply = new Ok<SettingsView, IpcError>(new SettingsView(new Dictionary<string, string> { ["search.thumbnails"] = "false" }));
        using var fixture = Create(client);

        await fixture.Screen.OpenAsync(Token);
        await fixture.Screen.ThumbnailsLoaded.WaitAsync(Token);

        fixture.Screen.ShowThumbnails.ShouldBeFalse();
        fixture.Loader.Asked.ShouldBeEmpty();
        client.Sent.ShouldBeEmpty();

        fixture.Screen.ShowThumbnails = true;
        await fixture.Screen.ThumbnailsLoaded.WaitAsync(Token);

        client.Sent.ShouldHaveSingleItem().ShouldBe(new SetSetting("search.thumbnails", "true"));
        fixture.Screen.Results[0].HasThumbnail.ShouldBeTrue();

        fixture.Screen.ShowThumbnails = false;

        fixture.Screen.Results[0].HasThumbnail.ShouldBeFalse();
    }

    [Fact]
    public async Task size_the_tiles_from_the_daemon_and_save_a_new_size_once_the_slider_rests()
    {
        var client = Client([], files: [File("photo.jpg", 1, "/root/photo.jpg", null)]);
        client.SettingsReply = new Ok<SettingsView, IpcError>(new SettingsView(new Dictionary<string, string> { ["search.thumbnail-size"] = "128" }));
        var timers = new ManualTimerProvider();
        using var fixture = Create(client, timers);
        await fixture.Screen.OpenAsync(Token);
        await fixture.Screen.ThumbnailsLoaded.WaitAsync(Token);

        fixture.Screen.ThumbnailSize.Value.ShouldBe(128);

        fixture.Screen.ThumbnailSize.Value = 144;
        fixture.Screen.ThumbnailSize.Value = 160;

        client.Sent.ShouldBeEmpty();

        timers.FireDue();
        await fixture.Screen.ThumbnailSize.Saved.WaitAsync(Token);

        client.Sent.ShouldHaveSingleItem().ShouldBe(new SetSetting("search.thumbnail-size", "160"));
        fixture.Loader.Asked.ShouldHaveSingleItem();
        fixture.Screen.Results[0].HasThumbnail.ShouldBeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("big")]
    [InlineData("32")]
    [InlineData("272")]
    [InlineData("70")]
    public async Task size_the_tiles_at_64_when_the_stored_size_is_missing_or_invalid(string? stored)
    {
        var client = Client([]);
        var settings = new Dictionary<string, string>();
        if (stored is not null) settings["search.thumbnail-size"] = stored;
        client.SettingsReply = new Ok<SettingsView, IpcError>(new SettingsView(settings));
        using var fixture = Create(client);

        await fixture.Screen.OpenAsync(Token);

        fixture.Screen.ThumbnailSize.Value.ShouldBe(64);
        (ThumbnailSizeViewModel.Minimum, ThumbnailSizeViewModel.Maximum, ThumbnailSizeViewModel.Step).ShouldBe((48, 256, 16));
        fixture.Screen.ThumbnailSizeLabel.ShouldBe("Thumbnail size");
    }

    [Fact]
    public async Task keep_the_results_and_say_why_when_the_daemon_fails()
    {
        var client = Client([], files: [File("a.txt", 1, null, null)]);
        using var fixture = Create(client);
        await fixture.Screen.SearchCommand.ExecuteAsync(null);
        client.SearchReply = _ => new Fail<FileSearchView, IpcError>(new HandlerFailed("No files."));

        await fixture.Screen.SearchCommand.ExecuteAsync(null);

        fixture.Screen.ErrorMessage.ShouldBe("No files.");
        fixture.Screen.Results.Count.ShouldBe(1);
    }

    private static SearchTermChoiceViewModel Term(SearchViewModel screen, Guid id) => screen.Categories.SelectMany(category => category.Terms).Single(term => term.Id == id);

    private static FileSearchResultView File(string path, long size, string? localPath, string? term, params string[] categories)
        => new(Guid.NewGuid(), path, size, categories, "me@example.com", localPath, term);

    private static FakeIpcClient Client(List<SearchFiles> asked, int? total = null, FileSearchResultView[]? files = null) => new([], available: true)
    {
        SearchCategoriesReply = new Ok<SearchCategoriesView, IpcError>(new SearchCategoriesView([
            new SearchCategoryView(Document, "Document", [new SearchTermView(Pdf, "pdf", 3)]),
            new SearchCategoryView(Photo, "Photo", [new SearchTermView(Lake, "lake", 1), new SearchTermView(Storm, "storm", 1042)])])),
        SearchReply = query =>
        {
            asked.Add(query);

            return new Ok<FileSearchView, IpcError>(new FileSearchView(total ?? files?.Length ?? 0, files ?? []));
        }
    };

    private static Fixture Create(FakeIpcClient client, TimeProvider? time = null)
    {
        var loader = new FakeThumbnailLoader();
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddCloudSyncUi();
        builder.Services.AddSingleton<Func<IIpcClient>>(_ => () => client);
        builder.Services.AddSingleton<IThumbnailLoader>(loader);
        if (time is not null) builder.Services.AddSingleton(time);
        var host = builder.Build();

        return new Fixture(host, host.Screen<SearchViewModel>(), loader);
    }

    private sealed record Fixture(IHost Host, SearchViewModel Screen, FakeThumbnailLoader Loader) : IDisposable
    {
        public void Dispose() => Host.Dispose();
    }

    private sealed class FakeThumbnailLoader : IThumbnailLoader
    {
        public List<string> Asked { get; } = [];

        public IImage? Reply { get; set; } = new DrawingImage();

        public Task<IImage?> LoadAsync(string path, CancellationToken cancellationToken)
        {
            Asked.Add(path);

            return Task.FromResult(Reply);
        }
    }
}
