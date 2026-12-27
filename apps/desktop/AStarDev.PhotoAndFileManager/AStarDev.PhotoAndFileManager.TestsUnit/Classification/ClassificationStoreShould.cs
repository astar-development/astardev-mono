using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification;
using Microsoft.EntityFrameworkCore;
using static AStarDev.PhotoAndFileManager.TestsUnit.Classification.ClassificationFixture;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Classification;

public sealed class ClassificationStoreShould : IDisposable
{
    private readonly ClassificationFixture fixture = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private ClassificationStore Store => fixture.Store;

    [Fact]
    public async Task list_categories_by_name_ignoring_case()
    {
        var place = await fixture.AddCategoryAsync("place");
        var colour = await fixture.AddCategoryAsync("Colour");

        Ok(await Store.CategoriesAsync(Token)).ShouldBe([colour, place]);
    }

    [Fact]
    public async Task refuse_a_category_name_that_is_taken_ignoring_case()
    {
        _ = await fixture.AddCategoryAsync("Colour");
        var place = await fixture.AddCategoryAsync("Place");

        Refused(await Store.AddCategoryAsync(new Category(Guid.NewGuid(), "COLOUR"), Token)).ShouldBe(ClassificationFailure.CategoryNameTaken);
        Refused(await Store.RenameCategoryAsync(place.Id, "colour", Token)).ShouldBe(ClassificationFailure.CategoryNameTaken);
    }

    [Fact]
    public async Task give_the_stored_category_when_its_name_is_added_again()
    {
        var colour = await fixture.AddCategoryAsync("Colour");

        Ok(await Store.GetOrAddCategoryAsync(new Category(Guid.NewGuid(), "COLOUR"), Token)).ShouldBe(colour);
    }

    [Fact]
    public async Task rename_a_category_also_when_only_its_casing_changes()
    {
        var colour = await fixture.AddCategoryAsync("colour");

        _ = Ok(await Store.RenameCategoryAsync(colour.Id, "Colour", Token));

        Ok(await Store.CategoriesAsync(Token)).ShouldBe([colour with { Name = "Colour" }]);
    }

    [Fact]
    public async Task remove_a_category_only_when_it_holds_no_terms()
    {
        var colour = await fixture.AddCategoryAsync("Colour");
        var red = await fixture.AddTermAsync("red", colour.Id);

        Refused(await Store.RemoveCategoryAsync(colour.Id, Token)).ShouldBe(ClassificationFailure.CategoryNotEmpty);
        _ = Ok(await Store.RemoveTermAsync(red.Id, Token));
        _ = Ok(await Store.RemoveCategoryAsync(colour.Id, Token));

        Ok(await Store.CategoriesAsync(Token)).ShouldBeEmpty();
    }

    [Fact]
    public async Task say_what_is_missing()
    {
        var missing = Guid.NewGuid();
        var colour = await fixture.AddCategoryAsync("Colour");

        Refused(await Store.RenameCategoryAsync(missing, "New", Token)).ShouldBe(ClassificationFailure.CategoryNotFound);
        Refused(await Store.RemoveCategoryAsync(missing, Token)).ShouldBe(ClassificationFailure.CategoryNotFound);
        Refused(await Store.AddTermAsync(new Term(missing, "red", missing, TermSource.User, TermStatus.Active), Token)).ShouldBe(ClassificationFailure.CategoryNotFound);
        Refused(await Store.AddMissingTermsAsync([new Term(missing, "red", missing, TermSource.User, TermStatus.Active)], Token)).ShouldBe(ClassificationFailure.CategoryNotFound);
        Refused(await Store.UpdateTermAsync(new Term(missing, "red", colour.Id, TermSource.User, TermStatus.Active), Token)).ShouldBe(ClassificationFailure.TermNotFound);
        Refused(await Store.RemoveTermAsync(missing, Token)).ShouldBe(ClassificationFailure.TermNotFound);
    }

    [Fact]
    public async Task hold_a_term_once_per_category()
    {
        var colour = await fixture.AddCategoryAsync("Colour");
        var place = await fixture.AddCategoryAsync("Place");
        _ = await fixture.AddTermAsync("china", colour.Id);
        var inPlace = await fixture.AddTermAsync("china", place.Id);

        Refused(await Store.AddTermAsync(new Term(Guid.NewGuid(), "china", colour.Id, TermSource.User, TermStatus.Active), Token)).ShouldBe(ClassificationFailure.TermTaken);
        Refused(await Store.UpdateTermAsync(inPlace with { CategoryId = colour.Id }, Token)).ShouldBe(ClassificationFailure.TermTaken);
    }

    [Fact]
    public async Task add_only_the_terms_that_are_missing()
    {
        var colour = await fixture.AddCategoryAsync("Colour");
        var red = await fixture.AddTermAsync("red", colour.Id, TermSource.User, TermStatus.Ignored);
        var blue = new Term(Guid.NewGuid(), "blue", colour.Id, TermSource.Seed, TermStatus.Active);

        _ = Ok(await Store.AddMissingTermsAsync([new Term(Guid.NewGuid(), "red", colour.Id, TermSource.Seed, TermStatus.Active), blue], Token));

        Ok(await Store.TermsAsync(Token)).ShouldBe([blue, red]);
    }

    [Fact]
    public async Task count_every_change_to_the_vocabulary_but_no_refusal()
    {
        var before = Store.Generation;
        var colour = await fixture.AddCategoryAsync("Colour");
        var red = await fixture.AddTermAsync("red", colour.Id);
        _ = await Store.AddTermAsync(red with { Id = Guid.NewGuid() }, Token);
        _ = await Store.UpdateTermAsync(red with { Status = TermStatus.Ignored }, Token);

        (Store.Generation - before).ShouldBe(3);
    }

    [Fact]
    public async Task replace_the_automatic_tags_of_a_file_and_keep_the_users()
    {
        var (file, terms) = await FileAndTermsAsync("red", "blue", "green");
        _ = Ok(await Store.AddUserTagAsync(file.ItemId, terms[0].Id, Token));
        _ = Ok(await Store.ReplaceAutomaticTagsAsync([new FileTerms(file, [terms[0].Id, terms[1].Id])], Token));

        _ = Ok(await Store.ReplaceAutomaticTagsAsync([new FileTerms(file, [terms[2].Id])], Token));

        (await fixture.TagsAsync()).ShouldBe([(file.Path, "green", TagOrigin.Automatic), (file.Path, "red", TagOrigin.User)]);
    }

    [Fact]
    public async Task keep_a_user_tag_the_users_when_classification_finds_the_same_term()
    {
        var (file, terms) = await FileAndTermsAsync("red");
        _ = Ok(await Store.AddUserTagAsync(file.ItemId, terms[0].Id, Token));

        _ = Ok(await Store.ReplaceAutomaticTagsAsync([new FileTerms(file, [terms[0].Id])], Token));
        _ = Ok(await Store.ReplaceAutomaticTagsAsync([new FileTerms(file, [])], Token));

        (await fixture.TagsAsync()).ShouldBe([(file.Path, "red", TagOrigin.User)]);
    }

    [Fact]
    public async Task make_an_automatic_tag_the_users_without_a_duplicate()
    {
        var (file, terms) = await FileAndTermsAsync("red");
        _ = Ok(await Store.ReplaceAutomaticTagsAsync([new FileTerms(file, [terms[0].Id])], Token));

        _ = Ok(await Store.AddUserTagAsync(file.ItemId, terms[0].Id, Token));
        _ = Ok(await Store.AddUserTagAsync(file.ItemId, terms[0].Id, Token));

        (await fixture.TagsAsync()).ShouldBe([(file.Path, "red", TagOrigin.User)]);
    }

    [Fact]
    public async Task leave_out_files_and_terms_that_are_gone_and_files_renamed_meanwhile()
    {
        var (file, terms) = await FileAndTermsAsync("red");
        var renamed = (await fixture.AddFilesAsync("new/name.jpg")).Single();

        _ = Ok(await Store.ReplaceAutomaticTagsAsync(
            [new FileTerms(new ClassifiableFile(Guid.NewGuid(), "gone.jpg"), [terms[0].Id]), new FileTerms(renamed with { Path = "old/name.jpg" }, [terms[0].Id]), new FileTerms(file, [terms[0].Id, Guid.NewGuid()])], Token));

        (await fixture.TagsAsync()).ShouldBe([(file.Path, "red", TagOrigin.Automatic)]);
        Ok(await Store.PendingFilesAsync(10, Token)).ShouldBe([renamed]);
    }

    [Fact]
    public async Task write_and_count_the_tags_of_more_files_than_one_batch()
    {
        var (_, terms) = await FileAndTermsAsync("red");
        var files = await fixture.AddFilesAsync([.. Enumerable.Range(0, 2500).Select(number => $"many/{number}.txt")]);

        _ = Ok(await Store.ReplaceAutomaticTagsAsync([.. files.Select(file => new FileTerms(file, [terms[0].Id]))], Token));

        Ok(await Store.FileCountsAsync(Token)).ShouldBe(new Dictionary<Guid, int> { [terms[0].Id] = 2500 });
    }

    [Fact]
    public async Task remove_the_tags_of_a_file_or_term_with_it()
    {
        var (file, terms) = await FileAndTermsAsync("red", "blue");
        var other = (await fixture.AddFilesAsync("notes.txt")).Single();
        foreach (var tagged in new[] { file, other }) _ = Ok(await Store.ReplaceAutomaticTagsAsync([new FileTerms(tagged, [terms[0].Id, terms[1].Id])], Token));
        await using (var context = fixture.Database.CreateContext())
        {
            _ = await context.Photos.Where(photo => photo.ItemId == file.ItemId).ExecuteDeleteAsync(Token);
        }

        _ = Ok(await Store.RemoveTermAsync(terms[0].Id, Token));

        (await fixture.TagsAsync()).ShouldBe([("notes.txt", "blue", TagOrigin.Automatic)]);
        Ok(await Store.FileCountsAsync(Token)).ShouldBe(new Dictionary<Guid, int> { [terms[1].Id] = 1 });
    }

    [Fact]
    public async Task remove_one_tag_and_say_whether_there_was_one()
    {
        var (file, terms) = await FileAndTermsAsync("red", "blue");
        foreach (var term in terms) _ = Ok(await Store.AddUserTagAsync(file.ItemId, term.Id, Token));

        Ok(await Store.RemoveTagAsync(file.ItemId, terms[0].Id, Token)).ShouldBeTrue();
        Ok(await Store.RemoveTagAsync(file.ItemId, terms[0].Id, Token)).ShouldBeFalse();

        (await fixture.TagsAsync()).ShouldBe([(file.Path, "blue", TagOrigin.User)]);
    }

    [Fact]
    public async Task refuse_a_user_tag_on_a_missing_file_or_with_a_missing_term()
    {
        var (file, terms) = await FileAndTermsAsync("red");

        Refused(await Store.AddUserTagAsync(Guid.NewGuid(), terms[0].Id, Token)).ShouldBe(ClassificationFailure.FileNotFound);
        Refused(await Store.AddUserTagAsync(file.ItemId, Guid.NewGuid(), Token)).ShouldBe(ClassificationFailure.TermNotFound);
    }

    [Fact]
    public async Task page_through_every_kind_of_file()
    {
        var files = await fixture.AddFilesAsync("a.jpg", "b.txt", "c.jpg", "d.pdf", "e.jpg");
        List<ClassifiableFile> seen = [];
        IReadOnlyList<ClassifiableFile> page;
        do
        {
            page = Ok(await Store.FilesAsync(seen.LastOrDefault()?.ItemId, 2, Token));
            seen.AddRange(page);
        }
        while (page.Count == 2);

        seen.Count.ShouldBe(5);
        seen.ShouldBe(files, ignoreOrder: true);
    }

    [Fact]
    public async Task remember_the_seed_version_and_the_last_reclassify()
    {
        Ok(await Store.SeedVersionAsync(Token)).ShouldBeOfType<Option<string>.None>();
        Ok(await Store.LastReclassifyAsync(Token)).ShouldBeOfType<Option<ReclassifyRun>.None>();
        var run = new ReclassifyRun(new DateTimeOffset(2026, 12, 27, 9, 30, 0, TimeSpan.Zero), "2");

        _ = Ok(await Store.SaveSeedVersionAsync("2", Token));
        _ = Ok(await Store.SaveReclassifyAsync(run, Token));

        Ok(await Store.SeedVersionAsync(Token)).ShouldBeOfType<Option<string>.Some>().Value.ShouldBe("2");
        Ok(await Store.LastReclassifyAsync(Token)).ShouldBeOfType<Option<ReclassifyRun>.Some>().Value.ShouldBe(run);
    }

    public void Dispose() => fixture.Dispose();

    private async Task<(ClassifiableFile File, List<Term> Terms)> FileAndTermsAsync(params string[] texts)
    {
        var category = await fixture.AddCategoryAsync("Colour");
        List<Term> terms = [];
        foreach (var text in texts) terms.Add(await fixture.AddTermAsync(text, category.Id));

        return ((await fixture.AddFilesAsync("holiday/beach.jpg")).Single(), terms);
    }
}
