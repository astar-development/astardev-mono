using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.Classification.Seeding;
using static AStarDev.PhotoAndFileManager.TestsUnit.Classification.ClassificationFixture;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Classification.Seeding;

public sealed class ClassificationSeederShould : IDisposable
{
    private readonly ClassificationFixture fixture = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task apply_the_shipped_seed_once()
    {
        fixture.Seed = ClassificationSeed.Shipped();

        (await fixture.Seeder.SeedAsync(Token)).ShouldBeTrue();
        var changes = fixture.Store.Generation;
        (await fixture.Seeder.SeedAsync(Token)).ShouldBeTrue();

        fixture.Store.Generation.ShouldBe(changes);
        Ok(await fixture.Store.TermsAsync(Token)).Count.ShouldBeGreaterThan(30_000);
        Ok(await fixture.Store.CategoriesAsync(Token)).Select(category => category.Name).ShouldContain("Place");
    }

    [Fact]
    public async Task store_each_term_once_in_its_normal_form_and_skip_blank_ones()
    {
        await fixture.SeedAsync((" Red ", "Colour"), ("red", "colour"), ("   ", "Colour"));

        Ok(await fixture.Store.TermsAsync(Token)).Select(term => (term.Text, term.Source, term.Status)).ShouldBe([("red", TermSource.Seed, TermStatus.Active)]);
        Ok(await fixture.Store.CategoriesAsync(Token)).Select(category => category.Name).ShouldBe(["Colour", "Place"]);
    }

    [Fact]
    public async Task keep_a_term_the_user_ignored_when_a_newer_seed_ships_it()
    {
        await fixture.SeedAsync(("red", "Colour"));
        var red = Ok(await fixture.Store.TermsAsync(Token)).Single();
        _ = Ok(await fixture.Store.UpdateTermAsync(red with { Status = TermStatus.Ignored }, Token));
        fixture.Seed = SeedOf("2", ("red", "Colour"), ("blue", "Colour"));

        (await fixture.Seeder.SeedAsync(Token)).ShouldBeTrue();

        Ok(await fixture.Store.TermsAsync(Token)).Select(term => (term.Text, term.Status)).ShouldBe([("blue", TermStatus.Active), ("red", TermStatus.Ignored)]);
    }

    [Fact]
    public async Task change_nothing_when_a_term_names_an_unknown_category()
    {
        fixture.Seed = SeedOf("1", ("red", "Colour"), ("rain", "Weather"));

        (await fixture.Seeder.SeedAsync(Token)).ShouldBeFalse();

        Ok(await fixture.Store.SeedVersionAsync(Token)).ShouldBeOfType<Option<string>.None>();
        Ok(await fixture.Store.TermsAsync(Token)).ShouldBeEmpty();
    }

    [Fact]
    public async Task fail_when_the_seed_cannot_be_loaded()
    {
        fixture.Seed = new Fail<ClassificationSeed, string>("broken");

        (await fixture.Seeder.SeedAsync(Token)).ShouldBeFalse();

        Ok(await fixture.Store.SeedVersionAsync(Token)).ShouldBeOfType<Option<string>.None>();
    }

    [Fact]
    public async Task not_record_the_version_when_the_terms_cannot_be_stored()
    {
        await fixture.ExecuteAsync("CREATE TRIGGER RefuseTerms BEFORE INSERT ON Terms BEGIN SELECT RAISE(FAIL, 'refused'); END");
        fixture.Seed = SeedOf("1", ("red", "Colour"));

        (await fixture.Seeder.SeedAsync(Token)).ShouldBeFalse();

        Ok(await fixture.Store.SeedVersionAsync(Token)).ShouldBeOfType<Option<string>.None>();
    }

    [Fact]
    public async Task honour_cancellation()
        => await Should.ThrowAsync<OperationCanceledException>(() => fixture.Seeder.SeedAsync(new CancellationToken(true)));

    public void Dispose() => fixture.Dispose();
}
