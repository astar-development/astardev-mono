using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.Tags;
using AStarDev.PhotoAndFileManager.TestsUnit.Classification;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Tags;

public sealed class TagVocabularyShould : IDisposable
{
    private readonly ClassificationFixture fixture = new();

    [Fact]
    public async Task read_the_active_terms_of_the_chosen_categories_with_the_scene_starters()
    {
        foreach (var (name, terms) in new[]
        {
            ("Place", "paris"), ("object", "chair -lamp lake"), ("Colour", "red"), ("Clothing", "hat"), ("Car", "audi"), ("Scene", "-beach harbour")
        })
        {
            var category = await fixture.AddCategoryAsync(name);
            foreach (var term in terms.Split(' ')) _ = await fixture.AddTermAsync(term.TrimStart('-'), category.Id, status: term[0] == '-' ? TermStatus.Ignored : TermStatus.Active);
        }

        var labels = ClassificationFixture.Ok(await TagVocabulary.ReadAsync(fixture.Store, TestContext.Current.CancellationToken));

        labels.Where(label => label.Category != TagVocabulary.Scene).ShouldBe([new("Car", "audi"), new("Clothing", "hat"), new("Colour", "red"), new("Object", "chair"), new("Object", "lake")]);
        labels.Where(label => label.Category == TagVocabulary.Scene).Select(label => label.Term)
            .ShouldBe(TagVocabulary.SceneStarters.Where(term => term is not "beach" and not "lake").Append("harbour").Order(StringComparer.Ordinal));
    }

    [Fact]
    public void word_each_label_as_a_sentence_about_a_photo()
    {
        new TagLabel("Scene", "beach").Prompt.ShouldBe("a photo of a beach");
        new TagLabel("Colour", "red").Prompt.ShouldBe("a photo of something red");
        new TagLabel("Car", "swift").Prompt.ShouldBe("a photo of a swift car");
        new TagLabel("Clothing", "hat").Prompt.ShouldBe("a photo of a person wearing hat");
    }

    [Fact]
    public void key_the_vocabulary_by_its_labels()
    {
        TagLabel[] labels = [new("Scene", "beach"), new("Object", "chair")];

        TagVocabulary.Key(labels).ShouldBe(TagVocabulary.Key([new("Scene", "beach"), new("Object", "chair")]));
        TagVocabulary.Key(labels).ShouldNotBe(TagVocabulary.Key([new("Scene", "beach")]));
        TagVocabulary.Key(labels).Length.ShouldBe(16);
    }

    public void Dispose() => fixture.Dispose();
}
