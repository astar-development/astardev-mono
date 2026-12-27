using System.Text.Json;
using System.Text;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification.Transfer;
using AStarDev.PhotoAndFileManager.Classification;
using static AStarDev.PhotoAndFileManager.TestsUnit.Classification.ClassificationFixture;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Classification.Transfer;

public sealed class ClassificationTransferShould
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task export_every_category_term_and_unreviewed_suggestion_with_counts()
    {
        using var host = new ClassificationFixture();
        var category = await host.AddCategoryAsync("Weather");
        await host.AddTermAsync("storm", category.Id, TermSource.User, TermStatus.Active);
        await host.AddTermAsync("drizzle", category.Id, TermSource.Seed, TermStatus.Ignored);
        await host.AddFilesAsync("Zorblax/Jennifer.jpg");

        using var file = JsonDocument.Parse(await ExportAsync(host));

        var root = file.RootElement;
        root.GetProperty("version").GetInt32().ShouldBe(1);
        root.GetProperty("categories").EnumerateArray().Select(entry => entry.GetProperty("name").GetString()).ShouldBe(["Weather"]);
        root.GetProperty("terms").EnumerateArray().Select(entry => (entry.GetProperty("text").GetString(), entry.GetProperty("category").GetString(), entry.GetProperty("source").GetString(), entry.GetProperty("status").GetString(), entry.GetProperty("imageCount").GetInt32()))
            .ShouldBe([("drizzle", "Weather", "Seed", "Ignored", 0), ("storm", "Weather", "User", "Active", 0)]);
        root.GetProperty("suggestions").EnumerateArray().Select(entry => (entry.GetProperty("word").GetString(), entry.GetProperty("imageCount").GetInt32(), entry.GetProperty("isFirstName").GetBoolean()))
            .ShouldBe([("jennifer", 1, true), ("zorblax", 1, false)]);
    }

    [Fact]
    public async Task export_the_number_of_files_linked_to_a_term()
    {
        using var host = new ClassificationFixture();
        var category = await host.AddCategoryAsync("Weather");
        await host.AddTermAsync("zorblax", category.Id, TermSource.User, TermStatus.Active);
        await host.AddFilesAsync("Zorblax/a.jpg", "Zorblax/b.jpg");
        await host.Pending.RunAsync(Token);

        using var file = JsonDocument.Parse(await ExportAsync(host));

        file.RootElement.GetProperty("terms")[0].GetProperty("imageCount").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task restore_categories_and_terms_into_a_fresh_install()
    {
        using var source = new ClassificationFixture();
        var category = await source.AddCategoryAsync("Weather");
        await source.AddCategoryAsync("Empty");
        await source.AddTermAsync("storm", category.Id, TermSource.User, TermStatus.Active);
        await source.AddTermAsync("drizzle", category.Id, TermSource.Suggested, TermStatus.Ignored);
        await source.AddFilesAsync("Zorblax/a.jpg");
        using var target = new ClassificationFixture();

        await ImportedAsync(target, await ExportAsync(source));

        (await StateAsync(target)).ShouldBe(await StateAsync(source));
        (await CategoryNamesAsync(target)).ShouldBe(["Empty", "Weather"]);
    }

    [Fact]
    public async Task create_no_duplicates_when_the_same_file_is_imported_twice()
    {
        using var host = new ClassificationFixture();
        var file = FileWith("""{"text":"  Big   STORM ","category":"Weather","source":"User","status":"Active"}""");

        await ImportedAsync(host, file);
        await ImportedAsync(host, file);

        (await CategoryNamesAsync(host)).Count.ShouldBe(1);
        (await StateAsync(host)).ShouldBe([("Weather", "big storm", TermSource.User, TermStatus.Active)]);
    }

    [Fact]
    public async Task take_the_imported_source_and_status_on_a_clash_and_delete_nothing()
    {
        using var host = new ClassificationFixture();
        var category = await host.AddCategoryAsync("WEATHER");
        await host.AddTermAsync("storm", category.Id, TermSource.Seed, TermStatus.Active);
        await host.AddTermAsync("kept", category.Id, TermSource.User, TermStatus.Active);

        await ImportedAsync(host, FileWith("""{"text":"Storm","category":"Weather","source":"User","status":"Ignored"}"""));

        (await StateAsync(host)).ShouldBe([("WEATHER", "kept", TermSource.User, TermStatus.Active), ("WEATHER", "storm", TermSource.User, TermStatus.Ignored)]);
    }

    [Fact]
    public async Task count_the_categories_added_and_the_terms_added_or_updated()
    {
        using var host = new ClassificationFixture();
        var category = await host.AddCategoryAsync("Weather");
        await host.AddTermAsync("storm", category.Id, TermSource.Seed, TermStatus.Active);
        await host.AddTermAsync("rain", category.Id, TermSource.User, TermStatus.Active);
        var file = Encoding.UTF8.GetBytes(
            """{"version":1,"categories":[{"name":"weather"},{"name":"Place"}],"terms":[{"text":"storm","category":"weather","source":"User","status":"Active"},"""
            + """{"text":"rain","category":"weather","source":"User","status":"Active"},{"text":"hill","category":"Place","source":"User","status":"Active"}]}""");

        (await ImportedAsync(host, file)).ShouldBe(new ClassificationImportSummary(1, 2));
        (await ImportedAsync(host, file)).ShouldBe(new ClassificationImportSummary(0, 0));
    }

    [Fact]
    public async Task ignore_counts_and_never_import_suggestions()
    {
        using var host = new ClassificationFixture();

        await ImportedAsync(host, Encoding.UTF8.GetBytes("""{"version":1,"categories":[{"name":"Weather"}],"terms":[{"text":"storm","category":"Weather","source":"User","status":"Active","imageCount":999}],"suggestions":[{"word":"zorblax","imageCount":5,"isFirstName":false}]}"""));

        (await StateAsync(host)).ShouldBe([("Weather", "storm", TermSource.User, TermStatus.Active)]);
        Ok(await host.Store.FileCountsAsync(Token)).ShouldBeEmpty();
    }

    [Fact]
    public async Task accept_a_file_that_starts_with_a_byte_order_mark()
    {
        using var host = new ClassificationFixture();

        await ImportedAsync(host, [.. Encoding.UTF8.Preamble, .. FileWith("""{"text":"storm","category":"Weather","source":"User","status":"Active"}""")]);

        (await StateAsync(host)).Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"version":2,"categories":[],"terms":[]}""")]
    [InlineData("""{"version":1,"categories":[{"name":"New"}]}""")]
    [InlineData("""{"version":1,"categories":[null],"terms":[]}""")]
    [InlineData("""{"version":1,"categories":[{"name":"  "}],"terms":[]}""")]
    [InlineData("""{"version":1,"categories":[{"name":"New"}],"terms":[null]}""")]
    [InlineData("""{"version":1,"categories":[{"name":"New"}],"terms":[{"text":"ok","category":"New","source":"User","status":"Active"},{"text":" ","category":"New","source":"User","status":"Active"}]}""")]
    [InlineData("""{"version":1,"categories":[{"name":"New"}],"terms":[{"text":"ok","category":"Other","source":"User","status":"Active"}]}""")]
    [InlineData("""{"version":1,"categories":[{"name":"New"}],"terms":[{"text":"ok","category":"New","source":"1","status":"Active"}]}""")]
    [InlineData("""{"version":1,"categories":[{"name":"New"}],"terms":[{"text":"ok","category":"New","source":"User","status":"Gone"}]}""")]
    [InlineData("""{"version":1,"categories":[{"name":"New"}],"terms":[{"text":"ok","category":"New","source":"User"}]}""")]
    public async Task change_nothing_when_the_file_is_invalid(string content)
    {
        using var host = new ClassificationFixture();

        var result = await host.Transfer.ImportAsync(Encoding.UTF8.GetBytes(content), Token);

        Refused(result).ShouldBe(ClassificationFailure.InvalidImportFile);
        (await CategoryNamesAsync(host)).ShouldBeEmpty();
        (await StateAsync(host)).ShouldBeEmpty();
    }

    private static byte[] FileWith(string term) => Encoding.UTF8.GetBytes($$"""{"version":1,"categories":[{"name":"Weather"}],"terms":[{{term}}]}""");

    private static async Task<byte[]> ExportAsync(ClassificationFixture host) => Ok(await host.Transfer.ExportAsync(Token));

    private static async Task<ClassificationImportSummary> ImportedAsync(ClassificationFixture host, byte[] file) => Ok(await host.Transfer.ImportAsync(file, Token));

    private static async Task<List<string>> CategoryNamesAsync(ClassificationFixture host) => [.. Ok(await host.Store.CategoriesAsync(Token)).Select(category => category.Name)];

    private static async Task<List<(string Category, string Text, TermSource Source, TermStatus Status)>> StateAsync(ClassificationFixture host)
    {
        var names = Ok(await host.Store.CategoriesAsync(Token)).ToDictionary(category => category.Id, category => category.Name);

        return [.. Ok(await host.Store.TermsAsync(Token)).Select(term => (names[term.CategoryId], term.Text, term.Source, term.Status))];
    }
}
