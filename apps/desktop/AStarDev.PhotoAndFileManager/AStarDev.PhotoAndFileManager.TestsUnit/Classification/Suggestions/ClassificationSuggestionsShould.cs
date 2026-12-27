using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification.Suggestions;
using AStarDev.PhotoAndFileManager.Classification;
using static AStarDev.PhotoAndFileManager.TestsUnit.Classification.ClassificationFixture;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Classification.Suggestions;

public sealed class ClassificationSuggestionsShould : IDisposable
{
    private readonly ClassificationFixture fixture = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task rank_unreviewed_words_by_file_count_then_alphabetically()
    {
        await SeedAsync();
        await fixture.AddFilesAsync("Zorblax/plimbus.jpg", "Zorblax/Quillon.jpg", "Quillon/other.txt");

        var suggestions = await SuggestionsAsync();

        suggestions.Select(suggestion => (suggestion.Word, suggestion.FileCount)).Take(3).ShouldBe([("quillon", 2), ("zorblax", 2), ("plimbus", 1)]);
    }

    [Fact]
    public async Task leave_out_words_that_are_already_terms_in_any_status()
    {
        await SeedAsync();
        await fixture.AddFilesAsync("Holiday/Zorblax.jpg");

        (await SuggestionsAsync()).Select(suggestion => suggestion.Word).ShouldBe(["zorblax"]);
    }

    [Fact]
    public async Task leave_out_common_english_words()
    {
        await SeedAsync();
        await fixture.AddFilesAsync("house/Zorblax.jpg");

        (await SuggestionsAsync()).Select(suggestion => suggestion.Word).ShouldBe(["zorblax"]);
    }

    [Fact]
    public async Task hint_that_a_word_is_a_first_name()
    {
        await SeedAsync();
        await fixture.AddFilesAsync("Zorblax/Jennifer.jpg");

        (await SuggestionsAsync()).Single(suggestion => suggestion.Word == "jennifer").Hint.ShouldBe(SuggestionHint.FirstName);
    }

    [Fact]
    public async Task promote_a_word_to_an_active_user_term_that_stops_being_suggested()
    {
        await SeedAsync();
        await fixture.AddFilesAsync("Zorblax/plimbus.jpg");
        var category = await FirstCategoryAsync();

        var promoted = await fixture.Suggestions.PromoteAsync(" Zorblax ", category.Id, Token);

        var term = Ok(promoted);
        (term.Text, term.Source, term.Status).ShouldBe(("zorblax", TermSource.User, TermStatus.Active));
        (await SuggestionsAsync()).Select(suggestion => suggestion.Word).ShouldNotContain("zorblax");
    }

    [Fact]
    public async Task give_one_term_for_parallel_promotes()
    {
        await SeedAsync();
        var category = await FirstCategoryAsync();
        var suggestions = fixture.Suggestions;

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => suggestions.PromoteAsync("zorblax", category.Id, Token)));

        Ok(await fixture.Store.TermsAsync(Token)).Count(term => term.Text == "zorblax").ShouldBe(1);
    }

    [Fact]
    public async Task not_suggest_an_ignored_word_again()
    {
        await SeedAsync();
        await fixture.AddFilesAsync("Zorblax/plimbus.jpg");
        var category = await FirstCategoryAsync();

        await fixture.Suggestions.IgnoreAsync("zorblax", category.Id, Token);

        (await SuggestionsAsync()).Select(suggestion => suggestion.Word).ShouldNotContain("zorblax");
    }

    [Fact]
    public async Task promote_a_previously_ignored_word()
    {
        await SeedAsync();
        var category = await FirstCategoryAsync();
        var suggestions = fixture.Suggestions;
        await suggestions.IgnoreAsync("zorblax", category.Id, Token);

        var promoted = await suggestions.PromoteAsync("zorblax", category.Id, Token);

        Ok(promoted).Status.ShouldBe(TermStatus.Active);
    }

    [Fact]
    public async Task refuse_a_blank_word()
    {
        await SeedAsync();
        var category = await FirstCategoryAsync();

        var result = await fixture.Suggestions.PromoteAsync("  ", category.Id, Token);

        Refused(result).ShouldBe(ClassificationFailure.TermTextEmpty);
    }

    [Fact]
    public async Task refuse_a_category_that_is_not_stored()
    {
        await SeedAsync();
        var missing = Guid.NewGuid();

        var result = await fixture.Suggestions.PromoteAsync("zorblax", missing, Token);

        Refused(result).ShouldBe(ClassificationFailure.CategoryNotFound);
    }

    [Fact]
    public async Task honour_cancellation()
    {
        await SeedAsync();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => fixture.Suggestions.FindAsync(cancelled.Token));
    }

    public void Dispose() => fixture.Dispose();

    private Task SeedAsync() => fixture.SeedAsync(("jpg", "Colour"), ("txt", "Colour"), ("holiday", "Place"));

    private async Task<Category> FirstCategoryAsync() => Ok(await fixture.Store.CategoriesAsync(Token))[0];

    private async Task<IReadOnlyList<ClassificationSuggestion>> SuggestionsAsync() => Ok(await fixture.Suggestions.FindAsync(Token));
}
