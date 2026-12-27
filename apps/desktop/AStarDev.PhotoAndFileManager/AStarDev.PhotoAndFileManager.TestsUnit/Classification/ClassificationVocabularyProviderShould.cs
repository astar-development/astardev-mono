using AStarDev.PhotoAndFileManager.Classification;
using static AStarDev.PhotoAndFileManager.TestsUnit.Classification.ClassificationFixture;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Classification;

public sealed class ClassificationVocabularyProviderShould : IDisposable
{
    private readonly ClassificationFixture fixture = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task keep_the_vocabulary_until_a_term_changes()
    {
        await fixture.SeedAsync(("red", "Colour"));
        var first = Ok(await fixture.Vocabulary.GetAsync(Token));

        var second = Ok(await fixture.Vocabulary.GetAsync(Token));
        _ = await fixture.AddTermAsync("blue", Ok(await fixture.Store.CategoriesAsync(Token))[0].Id);
        var third = Ok(await fixture.Vocabulary.GetAsync(Token));

        second.ShouldBeSameAs(first);
        third.Terms.Select(term => term.Text).ShouldBe(["blue", "red"], ignoreOrder: true);
    }

    [Fact]
    public async Task leave_out_ignored_terms()
    {
        var colour = await fixture.AddCategoryAsync("Colour");
        _ = await fixture.AddTermAsync("red", colour.Id, TermSource.User, TermStatus.Ignored);

        Ok(await fixture.Vocabulary.GetAsync(Token)).Terms.ShouldBeEmpty();
    }

    [Fact]
    public async Task try_again_after_a_failure()
    {
        await fixture.ExecuteAsync("ALTER TABLE Terms RENAME TO Hidden");
        Refused(await fixture.Vocabulary.GetAsync(Token)).ShouldBe(ClassificationFailure.Storage);
        await fixture.ExecuteAsync("ALTER TABLE Hidden RENAME TO Terms");

        _ = Ok(await fixture.Vocabulary.GetAsync(Token));
    }

    public void Dispose() => fixture.Dispose();
}
