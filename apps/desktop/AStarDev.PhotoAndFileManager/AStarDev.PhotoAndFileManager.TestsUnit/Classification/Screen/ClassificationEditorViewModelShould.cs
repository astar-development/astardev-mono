using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.Classification.Screen;
using AStarDev.PhotoAndFileManager.Localisation;
using static AStarDev.PhotoAndFileManager.TestsUnit.Classification.ClassificationFixture;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Classification.Screen;

public sealed class ClassificationEditorViewModelShould : IDisposable
{
    private readonly ClassificationFixture fixture = new();
    private int changes;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task add_a_category_by_its_trimmed_name_and_clear_the_box()
    {
        var editor = await EditorAsync();
        editor.NewCategoryName = "  Weather ";

        await editor.AddCategoryCommand.ExecuteAsync(null);

        (await NamesAsync()).ShouldBe(["Colour", "Place", "Weather"]);
        (editor.NewCategoryName, editor.MessageText, changes).ShouldBe((string.Empty, string.Empty, 1));
    }

    [Theory]
    [InlineData("colour", "A category with that name already exists.")]
    [InlineData("  ", "A category needs a name.")]
    public async Task refuse_a_taken_or_blank_category_name_and_keep_what_was_typed(string name, string reason)
    {
        var editor = await EditorAsync();
        editor.NewCategoryName = name;
        editor.SelectedCategory = editor.Categories.Single(category => category.Name == "Place");
        editor.RenameText = name;

        await editor.AddCategoryCommand.ExecuteAsync(null);
        (editor.NewCategoryName, editor.MessageText).ShouldBe((name, reason));
        await editor.RenameCategoryCommand.ExecuteAsync(null);

        (editor.RenameText, editor.MessageText, changes).ShouldBe((name, reason, 0));
        (await NamesAsync()).ShouldBe(["Colour", "Place"]);
    }

    [Fact]
    public async Task rename_the_chosen_category()
    {
        var editor = await EditorAsync();
        editor.SelectedCategory = editor.Categories.Single(category => category.Name == "Place");
        editor.RenameText.ShouldBe("Place");
        editor.RenameText = "Location";

        await editor.RenameCategoryCommand.ExecuteAsync(null);

        (await NamesAsync()).ShouldBe(["Colour", "Location"]);
    }

    [Fact]
    public async Task remove_a_category_only_when_it_holds_no_terms()
    {
        var editor = await EditorAsync();
        editor.SelectedCategory = editor.Categories.Single(category => category.Name == "Colour");
        await editor.RemoveCategoryCommand.ExecuteAsync(null);
        (editor.MessageText, editor.SelectedCategory?.Name).ShouldBe(("That category still holds terms, so it cannot be removed.", "Colour"));

        editor.SelectedCategory = editor.Categories.Single(category => category.Name == "Place");
        await editor.RemoveCategoryCommand.ExecuteAsync(null);

        (await NamesAsync()).ShouldBe(["Colour"]);
        editor.MessageText.ShouldBeEmpty();
    }

    [Fact]
    public async Task add_a_term_as_the_users_in_the_first_category_unless_another_is_chosen()
    {
        var editor = await EditorAsync();
        editor.NewTermCategory?.Name.ShouldBe("Colour");
        editor.NewTermText = " Dark   Blue ";

        await editor.AddTermCommand.ExecuteAsync(null);

        var added = (await TermsAsync()).Single(term => term.Text == "dark blue");
        (added.Source, added.Status, editor.NewTermText).ShouldBe((TermSource.User, TermStatus.Active, string.Empty));
    }

    [Fact]
    public async Task refuse_a_blank_term_or_one_without_a_category_and_keep_what_was_typed()
    {
        var editor = await EditorAsync();
        editor.NewTermText = " ";
        await editor.AddTermCommand.ExecuteAsync(null);
        editor.MessageText.ShouldBe("A term needs some text.");

        editor.NewTermText = "blue";
        editor.NewTermCategory = null;
        await editor.AddTermCommand.ExecuteAsync(null);

        (editor.NewTermText, editor.MessageText, changes).ShouldBe(("blue", "Choose a category first.", 0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task refuse_to_add_a_term_the_category_already_has_also_when_it_is_ignored(bool ignored)
    {
        var editor = await EditorAsync();
        var red = (await TermsAsync()).Single(term => term.Text == "red") with { Status = ignored ? TermStatus.Ignored : TermStatus.Active };
        _ = Ok(await fixture.Store.UpdateTermAsync(red, Token));
        editor.NewTermText = " RED";

        await editor.AddTermCommand.ExecuteAsync(null);

        (editor.NewTermText, editor.MessageText, changes).ShouldBe((" RED", "That category already holds that term.", 0));
        (await TermsAsync()).ShouldContain(red);
    }

    [Fact]
    public async Task keep_what_is_typed_while_a_change_is_being_stored()
    {
        var editor = await EditorAsync();
        var red = (await TermsAsync()).Single(term => term.Text == "red");
        editor.ShowTerm(RowOf(red));
        editor.EditText = "scarlet";
        // Raised once the change is stored, before the terms are read again.
        editor.Changed += () => editor.EditText = "crimson";

        await editor.SaveTermCommand.ExecuteAsync(null);
        editor.ShowTerm(RowOf(red with { Text = "scarlet" }));

        editor.EditText.ShouldBe("crimson");
    }

    [Fact]
    public async Task show_a_saved_term_as_it_was_stored()
    {
        var editor = await EditorAsync();
        var red = (await TermsAsync()).Single(term => term.Text == "red");
        editor.ShowTerm(RowOf(red));
        editor.EditText = "  Bright  RED ";

        await editor.SaveTermCommand.ExecuteAsync(null);
        editor.ShowTerm(RowOf((await TermsAsync()).Single(term => term.Id == red.Id)));

        editor.EditText.ShouldBe("bright red");
    }

    [Fact]
    public async Task make_an_edited_shipped_term_the_users_but_keep_the_source_when_it_is_only_ignored()
    {
        var editor = await EditorAsync();
        var red = (await TermsAsync()).Single(term => term.Text == "red");
        editor.ShowTerm(RowOf(red));
        editor.EditIgnored = true;

        await editor.SaveTermCommand.ExecuteAsync(null);
        (await TermsAsync()).Single(term => term.Id == red.Id).ShouldBe(red with { Status = TermStatus.Ignored });
        editor.EditText = "Scarlet";
        await editor.SaveTermCommand.ExecuteAsync(null);

        (await TermsAsync()).Single(term => term.Id == red.Id).ShouldBe(red with { Text = "scarlet", Source = TermSource.User, Status = TermStatus.Ignored });
    }

    [Fact]
    public async Task refuse_a_term_the_category_already_has_or_that_is_gone_and_keep_what_was_typed()
    {
        var editor = await EditorAsync();
        var red = (await TermsAsync()).Single(term => term.Text == "red");
        editor.ShowTerm(RowOf(red));
        editor.EditText = "GREEN";

        await editor.SaveTermCommand.ExecuteAsync(null);
        (editor.EditText, editor.MessageText).ShouldBe(("GREEN", "That category already holds that term."));
        _ = Ok(await fixture.Store.RemoveTermAsync(red.Id, Token));
        await editor.SaveTermCommand.ExecuteAsync(null);

        (editor.EditText, editor.MessageText, changes).ShouldBe(("GREEN", "That term no longer exists.", 0));
    }

    [Fact]
    public async Task remove_the_chosen_term()
    {
        var editor = await EditorAsync();
        editor.ShowTerm(RowOf((await TermsAsync()).Single(term => term.Text == "red")));

        await editor.RemoveTermCommand.ExecuteAsync(null);

        (await TermsAsync()).Select(term => term.Text).ShouldBe(["green"]);
        changes.ShouldBe(1);
    }

    public void Dispose() => fixture.Dispose();

    private static TermRow RowOf(Term term) => new(term.Id, term.Text, term.CategoryId, term.Status == TermStatus.Ignored, term.Text, string.Empty);

    private async Task<string[]> NamesAsync() => [.. Ok(await fixture.Store.CategoriesAsync(Token)).Select(category => category.Name)];

    private async Task<IReadOnlyList<Term>> TermsAsync() => Ok(await fixture.Store.TermsAsync(Token));

    private async Task<ClassificationEditorViewModel> EditorAsync()
    {
        await fixture.SeedAsync(("red", "Colour"), ("green", "Colour"));
        var editor = new ClassificationEditorViewModel(fixture.Store, LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage));
        editor.ShowCategories(Ok(await fixture.Store.CategoriesAsync(Token)));
        editor.Changed += () => changes++;

        return editor;
    }
}
