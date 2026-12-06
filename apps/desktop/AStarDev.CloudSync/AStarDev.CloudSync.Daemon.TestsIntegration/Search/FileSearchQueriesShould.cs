using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;
using static AStarDev.CloudSync.Daemon.TestsIntegration.ClassificationDaemonTestData;

namespace AStarDev.CloudSync.Daemon.TestsIntegration.Search;

public sealed class FileSearchQueriesShould
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task find_classified_files_with_their_categories_term_and_account()
    {
        await using var host = await SeededHostAsync(Token);
        await SaveFilesAsync(host, Token, "Pictures/beach.jpg", "Docs/c.txt");

        var view = await SearchAsync(host, new SearchFiles("BEACH", null, null, []));

        var file = view.Files.ShouldHaveSingleItem();
        view.Total.ShouldBe(1);
        file.Path.ShouldBe("Pictures/beach.jpg");
        file.Size.ShouldBe(10);
        file.AccountName.ShouldBe("id@example.com");
        file.Categories.ShouldContain("Photo");
        file.Term.ShouldNotBe("jpg");
        file.LocalPath.ShouldBeNull();
    }

    [Fact]
    public async Task list_only_the_categories_and_active_terms_linked_to_files_with_their_counts_in_name_order()
    {
        await using var host = await SeededHostAsync(Token);
        await SaveFilesAsync(host, Token, "Pictures/beach.jpg", "Pictures/sea.jpg", "Docs/c.txt");
        var all = Ok(await host.Services.GetRequiredService<ICategoryStore>().ListAsync(Token));

        var categories = await CategoriesAsync(host);

        categories.ShouldNotBeEmpty();
        categories.Count.ShouldBeLessThan(all.Count);
        categories.Select(category => category.Name).ShouldBe([.. categories.Select(category => category.Name).Order(StringComparer.OrdinalIgnoreCase)]);
        categories.ShouldAllBe(category => category.Terms.Count > 0 && category.Terms.All(term => term.FileCount > 0));
        categories.ShouldAllBe(category => category.Terms.Select(term => term.Text).SequenceEqual(category.Terms.Select(term => term.Text).Order(StringComparer.OrdinalIgnoreCase)));
        categories.Single(category => category.Name == "Photo").Terms.Single(term => term.Text == "jpg").FileCount.ShouldBe(2);

        var terms = host.Services.GetRequiredService<ITermStore>();
        var jpg = Ok(await terms.ListAsync(Token)).Single(term => term.Text == "jpg");
        Ok(await terms.UpdateAsync(jpg with { Status = TermStatus.Ignored }, Token));

        (await CategoriesAsync(host)).SelectMany(category => category.Terms).ShouldNotContain(term => term.Id == jpg.Id.Value);
    }

    [Fact]
    public async Task filter_by_a_term_the_daemon_lists()
    {
        await using var host = await SeededHostAsync(Token);
        await SaveFilesAsync(host, Token, "Pictures/beach.jpg", "Docs/c.txt");
        var jpg = (await CategoriesAsync(host)).Single(category => category.Name == "Photo").Terms.Single(term => term.Text == "jpg");

        var view = await SearchAsync(host, new SearchFiles("", null, null, [jpg.Id]));

        view.Files.Select(file => file.Path).ShouldBe(["Pictures/beach.jpg"]);
    }

    [Fact]
    public async Task filter_by_the_text_of_a_term_the_file_is_classified_by()
    {
        await using var host = await SeededHostAsync(Token);
        await SaveFilesAsync(host, Token, "Pictures/beach.jpg", "Docs/c.txt");
        var term = (await SearchAsync(host, new SearchFiles("beach", null, null, []))).Files.ShouldHaveSingleItem().Term.ShouldNotBeNull();

        var view = await SearchAsync(host, new SearchFiles("", null, null, [], Term: term.ToUpperInvariant()));

        view.Files.Select(file => file.Path).ShouldBe(["Pictures/beach.jpg"]);
    }

    [Fact]
    public async Task answer_at_most_a_hundred_files_that_fit_one_ipc_message_and_accept_out_of_range_paging()
    {
        await using var host = await SeededHostAsync(Token);
        var folder = new string('é', 380);
        await SaveFilesAsync(host, Token, [.. Enumerable.Range(0, 130).Select(index => $"{folder}/beach red car {index:D3}.jpg")]);

        var view = await SearchAsync(host, new SearchFiles("", null, null, [], FileSearchOrder.Name, false, -5, 100000));

        view.Total.ShouldBe(130);
        view.Files.Count.ShouldBe(100);
        System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(view).Length.ShouldBeLessThan(1024 * 1024);
    }

    private static async Task<IReadOnlyList<SearchCategoryView>> CategoriesAsync(DaemonTestHost host)
        => (await host.Services.GetRequiredService<SearchCategoriesQuery>().HandleAsync(new GetSearchCategories(), Token)).ShouldBeOfType<Ok<SearchCategoriesView, IpcError>>().Value.Categories;

    private static T Ok<T>(Result<T, ClassificationError> result) => result.ShouldBeOfType<Ok<T, ClassificationError>>().Value;

    private static async Task<FileSearchView> SearchAsync(DaemonTestHost host, SearchFiles query)
        => (await host.Services.GetRequiredService<FileSearchQuery>().HandleAsync(query, Token)).ShouldBeOfType<Ok<FileSearchView, IpcError>>().Value;
}
