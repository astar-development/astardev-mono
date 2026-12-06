using System.Text;
using System.Text.Json;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;
using static AStarDev.CloudSync.Classification.TestsUnit.SyncTestData;

namespace AStarDev.CloudSync.Classification.TestsUnit.Transfer;

public sealed class ClassificationTransferShould
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task export_every_category_term_and_unreviewed_suggestion_with_counts()
    {
        await using var host = await ClassificationTestHost.CreateAsync(Token);
        var category = await AddCategoryAsync(host, "Weather");
        await AddTermAsync(host, "storm", category, TermSource.User, TermStatus.Active);
        await AddTermAsync(host, "drizzle", category, TermSource.Seed, TermStatus.Ignored);
        await SaveFilesAsync(host, Token, "Zorblax/Jennifer.jpg");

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
        await using var host = await ClassificationTestHost.CreateAsync(Token);
        var category = await AddCategoryAsync(host, "Weather");
        await AddTermAsync(host, "zorblax", category, TermSource.User, TermStatus.Active);
        await SaveFilesAsync(host, Token, "Zorblax/a.jpg", "Zorblax/b.jpg");

        using var file = JsonDocument.Parse(await ExportAsync(host));

        file.RootElement.GetProperty("terms")[0].GetProperty("imageCount").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task restore_categories_and_terms_into_a_fresh_install()
    {
        await using var source = await ClassificationTestHost.CreateAsync(Token);
        var category = await AddCategoryAsync(source, "Weather");
        await AddCategoryAsync(source, "Empty");
        await AddTermAsync(source, "storm", category, TermSource.User, TermStatus.Active);
        await AddTermAsync(source, "drizzle", category, TermSource.Suggested, TermStatus.Ignored);
        await SaveFilesAsync(source, Token, "Zorblax/a.jpg");
        await using var target = await ClassificationTestHost.CreateAsync(Token);

        await ImportedAsync(target, await ExportAsync(source));

        (await StateAsync(target)).ShouldBe(await StateAsync(source));
        (await CategoryNamesAsync(target)).ShouldBe(["Empty", "Weather"]);
    }

    [Fact]
    public async Task create_no_duplicates_when_the_same_file_is_imported_twice()
    {
        await using var host = await ClassificationTestHost.CreateAsync(Token);
        var file = FileWith("""{"text":"  Big   STORM ","category":"Weather","source":"User","status":"Active"}""");

        await ImportedAsync(host, file);
        await ImportedAsync(host, file);

        (await CategoryNamesAsync(host)).Count.ShouldBe(1);
        (await StateAsync(host)).ShouldBe([("Weather", "big storm", TermSource.User, TermStatus.Active)]);
    }

    [Fact]
    public async Task take_the_imported_source_and_status_on_a_clash_and_delete_nothing()
    {
        await using var host = await ClassificationTestHost.CreateAsync(Token);
        var category = await AddCategoryAsync(host, "WEATHER");
        await AddTermAsync(host, "storm", category, TermSource.Seed, TermStatus.Active);
        await AddTermAsync(host, "kept", category, TermSource.User, TermStatus.Active);

        await ImportedAsync(host, FileWith("""{"text":"Storm","category":"Weather","source":"User","status":"Ignored"}"""));

        (await StateAsync(host)).ShouldBe([("WEATHER", "kept", TermSource.User, TermStatus.Active), ("WEATHER", "storm", TermSource.User, TermStatus.Ignored)]);
    }

    [Fact]
    public async Task count_the_categories_added_and_the_terms_added_or_updated()
    {
        await using var host = await ClassificationTestHost.CreateAsync(Token);
        var category = await AddCategoryAsync(host, "Weather");
        await AddTermAsync(host, "storm", category, TermSource.Seed, TermStatus.Active);
        await AddTermAsync(host, "rain", category, TermSource.User, TermStatus.Active);
        var file = Encoding.UTF8.GetBytes(
            """{"version":1,"categories":[{"name":"weather"},{"name":"Place"}],"terms":[{"text":"storm","category":"weather","source":"User","status":"Active"},"""
            + """{"text":"rain","category":"weather","source":"User","status":"Active"},{"text":"hill","category":"Place","source":"User","status":"Active"}]}""");

        (await ImportedAsync(host, file)).ShouldBe(new ClassificationImportSummary(1, 2));
        (await ImportedAsync(host, file)).ShouldBe(new ClassificationImportSummary(0, 0));
    }

    [Fact]
    public async Task ignore_counts_and_never_import_suggestions()
    {
        await using var host = await ClassificationTestHost.CreateAsync(Token);

        await ImportedAsync(host, Encoding.UTF8.GetBytes("""{"version":1,"categories":[{"name":"Weather"}],"terms":[{"text":"storm","category":"Weather","source":"User","status":"Active","imageCount":999}],"suggestions":[{"word":"zorblax","imageCount":5,"isFirstName":false}]}"""));

        (await StateAsync(host)).ShouldBe([("Weather", "storm", TermSource.User, TermStatus.Active)]);
        (await host.Services.GetRequiredService<IFileClassificationStore>().GetFileCountsAsync(Token)).ShouldBeOfType<Ok<IReadOnlyDictionary<TermId, int>, ClassificationError>>().Value.ShouldBeEmpty();
    }

    [Fact]
    public async Task accept_a_file_that_starts_with_a_byte_order_mark()
    {
        await using var host = await ClassificationTestHost.CreateAsync(Token);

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
        await using var host = await ClassificationTestHost.CreateAsync(Token);

        var result = await Transfer(host).ImportAsync(Encoding.UTF8.GetBytes(content), Token);

        result.ShouldBeOfType<Fail<ClassificationImportSummary, ClassificationError>>().Error.Value.ShouldBeOfType<InvalidImportFile>();
        (await CategoryNamesAsync(host)).ShouldBeEmpty();
        (await StateAsync(host)).ShouldBeEmpty();
    }

    private static byte[] FileWith(string term) => Encoding.UTF8.GetBytes($$"""{"version":1,"categories":[{"name":"Weather"}],"terms":[{{term}}]}""");

    private static IClassificationTransfer Transfer(ClassificationTestHost host) => host.Services.GetRequiredService<IClassificationTransfer>();

    private static async Task<byte[]> ExportAsync(ClassificationTestHost host)
        => (await Transfer(host).ExportAsync(Token)).ShouldBeOfType<Ok<byte[], ClassificationError>>().Value;

    private static async Task<ClassificationImportSummary> ImportedAsync(ClassificationTestHost host, byte[] file)
        => (await Transfer(host).ImportAsync(file, Token)).ShouldBeOfType<Ok<ClassificationImportSummary, ClassificationError>>().Value;

    private static async Task<CategoryId> AddCategoryAsync(ClassificationTestHost host, string name)
    {
        var category = new Category(new CategoryId(Guid.NewGuid()), name);
        (await host.Services.GetRequiredService<ICategoryStore>().AddAsync(category, Token)).ShouldBeOfType<Ok<Unit, ClassificationError>>();

        return category.Id;
    }

    private static async Task AddTermAsync(ClassificationTestHost host, string text, CategoryId category, TermSource source, TermStatus status)
        => (await host.Services.GetRequiredService<ITermStore>().AddAsync(new Term(new TermId(Guid.NewGuid()), text, category, source, status), Token)).ShouldBeOfType<Ok<Unit, ClassificationError>>();

    private static async Task<List<Category>> CategoriesAsync(ClassificationTestHost host)
        => [.. (await host.Services.GetRequiredService<ICategoryStore>().ListAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<Category>, ClassificationError>>().Value];

    private static async Task<List<string>> CategoryNamesAsync(ClassificationTestHost host) => [.. (await CategoriesAsync(host)).Select(category => category.Name)];

    private static async Task<List<(string Category, string Text, TermSource Source, TermStatus Status)>> StateAsync(ClassificationTestHost host)
    {
        var names = (await CategoriesAsync(host)).ToDictionary(category => category.Id, category => category.Name);
        var terms = (await host.Services.GetRequiredService<ITermStore>().ListAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<Term>, ClassificationError>>().Value;

        return [.. terms.Select(term => (names[term.CategoryId], term.Text, term.Source, term.Status))];
    }
}
