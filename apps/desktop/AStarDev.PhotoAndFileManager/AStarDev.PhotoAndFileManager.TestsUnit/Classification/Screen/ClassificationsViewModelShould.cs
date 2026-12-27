using System.Globalization;
using AStarDev.PhotoAndFileManager.Application;
using AStarDev.PhotoAndFileManager.Classification.Copying;
using AStarDev.PhotoAndFileManager.Classification.Screen;
using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.TestsUnit.Daemon;
using Microsoft.Extensions.Logging.Abstractions;
using static AStarDev.PhotoAndFileManager.TestsUnit.Classification.ClassificationFixture;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Classification.Screen;

public sealed class ClassificationsViewModelShould : IDisposable
{
    private readonly ClassificationFixture fixture = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task list_every_term_with_its_category_source_and_file_count()
    {
        await SeedAsync();

        var screen = await OpenedAsync();

        screen.Terms.Select(row => (row.Header, row.Detail)).ShouldBe([
            ("beach", "Place · yours · files: 3"), ("lake (ignored)", "Place · suggested · files: 0"), ("red", "Colour · shipped · files: 1")]);
        (screen.TermsSummary, screen.HasMoreTerms, screen.MessageText).ShouldBe(("Showing 3 of 3 terms", false, string.Empty));
    }

    [Fact]
    public async Task show_a_page_at_a_time()
    {
        await SeedAsync();
        var screen = await OpenedAsync(pageSize: 2);
        (screen.Terms.Count, screen.TermsSummary, screen.HasMoreTerms).ShouldBe((2, "Showing 2 of 3 terms", true));

        screen.ShowMoreTermsCommand.Execute(null);

        (screen.Terms.Count, screen.HasMoreTerms).ShouldBe((3, false));
    }

    [Fact]
    public async Task order_by_a_column_and_reverse_it_on_the_second_choice()
    {
        await SeedAsync();
        var screen = await OpenedAsync();

        await screen.OrderByCommand.ExecuteAsync(TermOrder.Files);
        Texts(screen).ShouldBe(["lake", "red", "beach"]);
        await screen.OrderByCommand.ExecuteAsync(TermOrder.Files);
        Texts(screen).ShouldBe(["beach", "red", "lake"]);
        await screen.OrderByCommand.ExecuteAsync(TermOrder.Category);
        Texts(screen).ShouldBe(["red", "beach", "lake"]);
    }

    [Theory]
    [InlineData("BEÁ", new[] { "beach" })]
    [InlineData(" place ", new[] { "beach", "lake" })]
    [InlineData("nothing", new string[0])]
    public async Task filter_by_term_or_category_ignoring_case_and_accents(string filter, string[] expected)
    {
        await SeedAsync();
        var screen = await OpenedAsync();

        screen.Filter = filter;
        await screen.ShowCommand.ExecutionTask!;

        Texts(screen).ShouldBe(expected);
        screen.MessageText.ShouldBe(expected.Length == 0 ? "No terms match." : string.Empty);
    }

    [Fact]
    public async Task list_the_chosen_terms_files_with_their_account_by_name_a_page_at_a_time()
    {
        await SeedAsync();
        var screen = await OpenedAsync(pageSize: 2);

        await ChooseAsync(screen, "beach");

        screen.Files.ShouldBe([new TermFile("z/a.jpg", "Ada"), new TermFile("a/b.txt", "Ada")]);
        (screen.FilesHeading, screen.FilesSummary, screen.HasMoreFiles).ShouldBe(("Files for beach", "Showing 2 of 3", true));
        await screen.ShowMoreFilesCommand.ExecuteAsync(null);
        (screen.Files.Count, screen.HasMoreFiles).ShouldBe((3, false));
    }

    [Fact]
    public async Task say_when_no_term_is_chosen_or_it_has_no_files()
    {
        await SeedAsync();
        var screen = await OpenedAsync();
        screen.FilesSummary.ShouldBe("Select a term to see its files.");

        await ChooseAsync(screen, "lake");

        screen.FilesSummary.ShouldBe("No file has this term.");
    }

    [Fact]
    public async Task list_the_files_an_ignored_term_still_has()
    {
        await SeedAsync();
        var screen = await OpenedAsync();
        await ChooseAsync(screen, "beach");
        screen.Editor.EditIgnored = true;

        await screen.Editor.SaveTermCommand.ExecuteAsync(null);
        await screen.RefreshCommand.ExecuteAsync(null);
        await screen.ReloadFilesCommand.ExecutionTask!;

        screen.SelectedTerm.ShouldNotBeNull().Header.ShouldBe("beach (ignored)");
        screen.Files.Count.ShouldBe(3);
    }

    [Fact]
    public async Task keep_the_chosen_term_the_pages_and_what_is_typed_when_the_terms_are_read_again()
    {
        await SeedAsync();
        var screen = await OpenedAsync(pageSize: 1);
        screen.ShowMoreTermsCommand.Execute(null);
        screen.ShowMoreTermsCommand.Execute(null);
        await ChooseAsync(screen, "red");
        screen.Editor.EditText = "scarlet";
        // As the list does when its rows are cleared.
        screen.Terms.CollectionChanged += (_, _) => screen.SelectedTerm = null;
        var before = screen.SelectedTerm;
        _ = await fixture.AddCategoryAsync("Animal");

        await screen.RefreshCommand.ExecuteAsync(null);

        (screen.Terms.Count, screen.SelectedTerm?.Text, screen.Editor.EditText, screen.Editor.EditCategory?.Name).ShouldBe((3, "red", "scarlet", "Colour"));
        // The list is only told to select it again by a new object.
        screen.SelectedTerm.ShouldNotBeSameAs(before);
    }

    [Fact]
    public async Task read_the_terms_again_after_a_change_and_keep_the_category_chosen_for_suggestions()
    {
        await SeedAsync();
        var screen = await OpenedAsync();
        screen.Suggestions.Category = screen.Editor.Categories.Single(category => category.Name == "Place");
        screen.Editor.NewCategoryName = "Animal";

        await screen.Editor.AddCategoryCommand.ExecuteAsync(null);
        await screen.RefreshCommand.ExecutionTask!;

        screen.Editor.Categories.Select(category => category.Name).ShouldBe(["Animal", "Colour", "Place"]);
        screen.Suggestions.Category?.Name.ShouldBe("Place");
    }

    [Fact]
    public async Task keep_the_edit_form_and_files_of_a_term_the_filter_hides_and_select_it_again_afterwards()
    {
        await SeedAsync();
        var screen = await OpenedAsync();
        await ChooseAsync(screen, "beach");
        screen.Editor.EditText = "seaside";

        screen.Filter = "red";
        await screen.ShowCommand.ExecutionTask!;
        (screen.SelectedTerm, screen.Editor.EditText, screen.Files.Count).ShouldBe((null, "seaside", 3));
        screen.Filter = string.Empty;
        await screen.ShowCommand.ExecutionTask!;

        (screen.SelectedTerm?.Text, screen.Editor.EditText).ShouldBe(("beach", "seaside"));
    }

    [Fact]
    public async Task clear_the_edit_form_and_files_when_the_chosen_term_is_removed()
    {
        await SeedAsync();
        var screen = await OpenedAsync();
        await ChooseAsync(screen, "beach");

        await screen.Editor.RemoveTermCommand.ExecuteAsync(null);
        await screen.RefreshCommand.ExecutionTask!;

        (screen.SelectedTerm, screen.Editor.HasSelectedTerm, screen.Files.Count, screen.FilesHeading).ShouldBe((null, false, 0, string.Empty));
    }

    [Fact]
    public async Task read_once_more_when_asked_again_during_a_read()
    {
        await SeedAsync();
        var screen = await OpenedAsync();
        var first = screen.RefreshCommand.ExecuteAsync(null);
        _ = await fixture.AddCategoryAsync("Animal");

        await Task.WhenAll(first, screen.RefreshCommand.ExecuteAsync(null));

        screen.Editor.Categories.Count.ShouldBe(3);
    }

    [Fact]
    public async Task keep_the_reason_the_terms_could_not_be_read_when_a_filter_is_typed()
    {
        await fixture.ExecuteAsync("DROP TABLE Terms");
        var screen = await OpenedAsync();

        screen.Filter = "red";
        await screen.ShowCommand.ExecutionTask!;

        screen.MessageText.ShouldStartWith("The photo index could not be read or changed: ");
    }

    [Fact]
    public async Task show_only_the_last_filter_when_it_is_typed_quickly()
    {
        await SeedAsync();
        var screen = await OpenedAsync();
        List<Task> runs = [];
        screen.ShowCommand.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(screen.ShowCommand.ExecutionTask) && screen.ShowCommand.ExecutionTask is { } run) runs.Add(run);
        };

        foreach (var typed in new[] { "l", "la", "lak", "r", "re" }) screen.Filter = typed;
        await Task.WhenAll(runs);

        Texts(screen).ShouldBe(["red"]);
    }

    [Fact]
    public async Task scan_for_suggestions_only_once_they_are_shown()
    {
        await SeedAsync();
        _ = await fixture.AddFilesAsync("qwyzzer/1.jpg");
        var screen = await OpenedAsync();
        screen.Suggestions.RefreshCommand.ExecutionTask.ShouldBeNull();

        screen.ShowsSuggestions = true;
        await screen.Suggestions.RefreshCommand.ExecutionTask!;

        screen.Suggestions.Rows.ShouldContain(row => row.Word == "qwyzzer");
    }

    [Fact]
    public async Task read_nothing_until_the_photo_manager_holds_the_terms_and_then_show_them()
    {
        await SeedAsync();

        var ready = new ClassificationReady();

        var screen = await OpenedAsync(ready: ready);
        await screen.OpenCommand.ExecuteAsync(null);

        (screen.Copy.IsReady, screen.Terms.Count).ShouldBe((false, 0));

        ready.Set();
        await screen.OpenCommand.ExecutionTask!;

        (screen.Copy.IsReady, screen.Terms.Count).ShouldBe((true, 3));
    }

    [Fact]
    public async Task say_why_the_terms_could_not_be_read()
    {
        await fixture.ExecuteAsync("DROP TABLE Terms");

        var screen = await OpenedAsync();

        screen.MessageText.ShouldStartWith("The photo index could not be read or changed: ");
    }

    public void Dispose() => fixture.Dispose();

    private static string[] Texts(ClassificationsViewModel screen) => [.. screen.Terms.Select(row => row.Text)];

    private static async Task ChooseAsync(ClassificationsViewModel screen, string text)
    {
        screen.SelectedTerm = screen.Terms.Single(row => row.Text == text);
        await screen.ReloadFilesCommand.ExecutionTask!;
    }

    private async Task<ClassificationsViewModel> OpenedAsync(int pageSize = 200, ClassificationReady? ready = null)
    {
        var english = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);
        var british = CultureInfo.GetCultureInfo("en-GB");
        var pickers = new NoPickers();
        var screen = new ClassificationsViewModel(fixture.Store, new ClassificationEditorViewModel(fixture.Store, english),
            new ClassificationSuggestionsViewModel(fixture.Suggestions, english, british), new ClassificationReclassifyViewModel(fixture.Reclassifier, fixture.Store, english, british, action => action()),
            new ClassificationTransferViewModel(fixture.Transfer, pickers, pickers, english), english, british,
            new ClassificationCopyViewModel(new ClassificationCopy(() => new FakeDaemon(), fixture.Database, NullLogger<ClassificationCopy>.Instance), ready ?? fixture.Ready, english, british, action => action()), pageSize);
        await screen.OpenCommand.ExecuteAsync(null);

        return screen;
    }

    private async Task SeedAsync()
    {
        var (colour, place) = (await fixture.AddCategoryAsync("Colour"), await fixture.AddCategoryAsync("Place"));
        var red = await fixture.AddTermAsync("red", colour.Id, TermSource.Seed);
        var beach = await fixture.AddTermAsync("beach", place.Id);
        _ = await fixture.AddTermAsync("lake", place.Id, TermSource.Suggested, TermStatus.Ignored);
        var files = await fixture.AddFilesAsync("z/a.jpg", "a/b.txt", "m/c.jpg");
        foreach (var file in files) _ = Ok(await fixture.Store.AddUserTagAsync(file.ItemId, beach.Id, Token));
        _ = Ok(await fixture.Store.AddUserTagAsync(files[0].ItemId, red.Id, Token));
    }

    private sealed class NoPickers : ISaveFilePicker, IOpenFilePicker
    {
        public Task<string?> PickSaveFileAsync(string title, string suggestedName, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

        public Task<string?> PickOpenFileAsync(string title, CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }
}
