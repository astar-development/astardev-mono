using System.Diagnostics;
using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Daemon.TestsIntegration.Search;

[Collection(LargeLibraryCollection.Name)]
public sealed class FileSearchVolumeShould
{
    private const int LargeTreeSize = 1_000_000;

    // Page 5,000 of 100 files.
    private const int DeepSkip = 499_900;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task search_a_million_files_by_each_filter_on_the_first_and_a_deep_page()
    {
        var library = await LargeLibraryDatabase.GetOrBuildAsync(LargeLibraryDatabase.Key(LargeTreeSize), Token);
        await using var host = DaemonTestHost.Create(seedDatabase: path =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.Copy(library, path);
        });
        await host.InitialiseDatabaseAsync(Token);
        var categories = (await host.Services.GetRequiredService<SearchCategoriesQuery>().HandleAsync(new GetSearchCategories(), Token)).ShouldBeOfType<Ok<SearchCategoriesView, IpcError>>().Value.Categories;
        var term = categories.ShouldHaveSingleItem().Terms.Single(entry => entry.Text == "term-3");
        await SearchAsync(host, new SearchFiles("", null, null, []));

        var everything = await TimeAsync(host, "everything", new SearchFiles("", null, null, []));
        var name = await TimeAsync(host, "name 'img_1'", new SearchFiles("img_1", null, null, []));
        var words = await TimeAsync(host, "name words '1 img'", new SearchFiles("1 img", null, null, []));
        var folders = await TimeAsync(host, "name and folders 'pictures 499 img'", new SearchFiles("pictures 499 img", null, null, [], IncludeFolders: true));
        var termText = await TimeAsync(host, "term text 'term-3'", new SearchFiles("", null, null, [], Term: "term-3"));
        var category = await TimeAsync(host, "category term 'term-3'", new SearchFiles("", null, null, [term.Id]));
        var account = await TimeAsync(host, "account", new SearchFiles("", null, null, [], AccountId: Guid.Parse("A0000000-0000-0000-0000-000000000001")));
        var images = await TimeAsync(host, "images only", new SearchFiles("", null, null, [], ImagesOnly: true));
        var seeded = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var modified = await TimeAsync(host, "modified on the seeded day", new SearchFiles("", null, null, [], ModifiedFrom: seeded, ModifiedBefore: seeded.AddDays(1)));
        await TimeAsync(host, "everything by size", new SearchFiles("", null, null, [], FileSearchOrder.Size));
        await TimeAsync(host, "everything by category", new SearchFiles("", null, null, [], FileSearchOrder.Category));

        everything.ShouldBe(LargeTreeSize);
        name.ShouldBeGreaterThan(0);
        words.ShouldBeGreaterThan(name);
        folders.ShouldBeGreaterThan(0);
        termText.ShouldBe(term.FileCount);
        category.ShouldBe(term.FileCount);
        account.ShouldBe(LargeTreeSize / 2);
        images.ShouldBe(LargeTreeSize);
        modified.ShouldBe(LargeTreeSize);
    }

    private static async Task<int> TimeAsync(DaemonTestHost host, string label, SearchFiles query)
    {
        var first = Stopwatch.StartNew();
        var page = await SearchAsync(host, query);
        first.Stop();
        var deep = Stopwatch.StartNew();
        await SearchAsync(host, query with { Skip = DeepSkip });
        deep.Stop();
        TestContext.Current.TestOutputHelper?.WriteLine($"{label}: {page.Total} files; page 1 in {first.Elapsed.TotalMilliseconds:F0} ms, page 5,000 in {deep.Elapsed.TotalMilliseconds:F0} ms.");

        return page.Total;
    }

    private static async Task<FileSearchView> SearchAsync(DaemonTestHost host, SearchFiles query)
        => (await host.Services.GetRequiredService<FileSearchQuery>().HandleAsync(query, Token)).ShouldBeOfType<Ok<FileSearchView, IpcError>>().Value;
}
