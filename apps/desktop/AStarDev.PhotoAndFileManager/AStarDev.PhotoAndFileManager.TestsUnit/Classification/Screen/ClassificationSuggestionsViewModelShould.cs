using System.Globalization;
using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.Classification.Screen;
using AStarDev.PhotoAndFileManager.Localisation;
using static AStarDev.PhotoAndFileManager.TestsUnit.Classification.ClassificationFixture;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Classification.Screen;

public sealed class ClassificationSuggestionsViewModelShould : IDisposable
{
    private readonly ClassificationFixture fixture = new();
    private readonly ClassificationSuggestionsViewModel screen;
    private int changes;

    public ClassificationSuggestionsViewModelShould()
    {
        screen = new ClassificationSuggestionsViewModel(fixture.Suggestions, LocalisationService.Load(typeof(LocalisationService).Assembly, "en-GB"), CultureInfo.InvariantCulture);
        screen.Changed += () => changes++;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task list_the_words_by_file_count_with_a_hint_for_first_names()
    {
        _ = await fixture.AddFilesAsync("zanzibar/1.jpg", "zanzibar/2.jpg", "alice/3.jpg");

        await screen.RefreshCommand.ExecuteAsync(null);

        screen.Rows.ShouldContain(new SuggestionRow("zanzibar", "files: 2"));
        screen.Rows.ShouldContain(new SuggestionRow("alice", "files: 1 · looks like a first name"));
        screen.Rows.IndexOf(screen.Rows.Single(row => row.Word == "zanzibar")).ShouldBeLessThan(screen.Rows.IndexOf(screen.Rows.Single(row => row.Word == "alice")));
        screen.MessageText.ShouldBeEmpty();
    }

    [Fact]
    public async Task say_that_nothing_was_found()
    {
        await screen.RefreshCommand.ExecuteAsync(null);

        (screen.MessageText, screen.SummaryText, screen.HasMore).ShouldBe(("No new words found in your file names.", string.Empty, false));
    }

    [Fact]
    public async Task say_it_is_scanning_and_let_a_newer_scan_replace_the_one_under_way()
    {
        _ = await fixture.AddFilesAsync("zanzibar/1.jpg");

        List<string> messages = [];
        screen.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(screen.MessageText)) messages.Add(screen.MessageText);
        };

        await Task.WhenAll(screen.RefreshCommand.ExecuteAsync(null), screen.RefreshCommand.ExecuteAsync(null));

        messages[0].ShouldBe("Scanning file names…");
        screen.Rows.Count(row => row.Word == "zanzibar").ShouldBe(1);
        screen.MessageText.ShouldBeEmpty();
    }

    [Fact]
    public async Task show_the_words_a_page_at_a_time()
    {
        // Letters only, as digits do not make words.
        var words = Enumerable.Range(0, 130).Select(n => $"zq{(char)('a' + (n / 26))}{(char)('a' + (n % 26))}xv").ToArray();
        _ = await fixture.AddFilesAsync([.. words.Select(word => word + "/1")]);

        await screen.RefreshCommand.ExecuteAsync(null);
        (screen.Rows.Count, screen.HasMore, screen.SummaryText).ShouldBe((100, true, "Showing the 100 most common of 130 words"));
        screen.LoadMoreCommand.Execute(null);

        (screen.Rows.Count, screen.HasMore).ShouldBe((130, false));
        screen.Rows.Select(row => row.Word).ShouldBe(words);
    }

    [Theory]
    [InlineData(true, "User", "Active")]
    [InlineData(false, "Suggested", "Ignored")]
    public async Task store_the_decision_and_stop_suggesting_the_word(bool promote, string source, string status)
    {
        var place = await fixture.AddCategoryAsync("Place");
        await ScanAsync();
        screen.Category = place;

        await (promote ? screen.PromoteCommand : screen.IgnoreCommand).ExecuteAsync(Zanzibar);

        var term = Ok(await fixture.Store.TermsAsync(Token)).ShouldHaveSingleItem();
        (term.Text, term.CategoryId, term.Source.ToString(), term.Status.ToString()).ShouldBe(("zanzibar", place.Id, source, status));
        screen.Rows.ShouldNotContain(row => row.Word == "zanzibar");
        changes.ShouldBe(1);
        await screen.RefreshCommand.ExecuteAsync(null);
        screen.Rows.ShouldNotContain(row => row.Word == "zanzibar");
    }

    [Fact]
    public async Task ask_for_a_category_first_and_store_nothing()
    {
        await ScanAsync();

        await screen.PromoteCommand.ExecuteAsync(Zanzibar);

        screen.MessageText.ShouldBe("Choose a category first.");
        Ok(await fixture.Store.TermsAsync(Token)).ShouldBeEmpty();
    }

    [Fact]
    public async Task keep_the_word_when_the_change_is_refused()
    {
        await ScanAsync();
        screen.Category = new Category(Guid.NewGuid(), "Gone");

        await screen.PromoteCommand.ExecuteAsync(Zanzibar);

        screen.MessageText.ShouldBe("That category no longer exists.");
        screen.Rows.ShouldContain(row => row.Word == "zanzibar");
        changes.ShouldBe(0);
    }

    public void Dispose() => fixture.Dispose();

    private SuggestionRow Zanzibar => screen.Rows.Single(row => row.Word == "zanzibar");

    private async Task ScanAsync()
    {
        _ = await fixture.AddFilesAsync("zanzibar/1.jpg");
        await screen.RefreshCommand.ExecuteAsync(null);
    }
}
