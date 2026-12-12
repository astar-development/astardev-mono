using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.Tags;
using AStarDev.PhotoManager.TestsUnit.Daemon;

namespace AStarDev.PhotoManager.TestsUnit.Tags;

public sealed class TagVocabularyShould
{
    private readonly FakeDaemon daemon = new();

    [Fact]
    public async Task read_the_active_terms_of_the_chosen_categories_page_by_page_with_the_scene_starters()
    {
        daemon.Terms.AddRange(Enumerable.Range(0, 600).Select(index => ("Place", $"town {index}", false)));
        daemon.Terms.AddRange([("Object", "Chair", false), ("object", "lamp", true), ("Object", "lake", false), ("Colour", "red", false), ("Clothing", "hat", false), ("Car", "audi", false),
            ("Scene", "beach", true), ("Scene", "harbour", false)]);

        var labels = (await TagVocabulary.ReadAsync(daemon, TestContext.Current.CancellationToken)).ShouldBeOfType<Ok<IReadOnlyList<TagLabel>, string>>().Value;

        labels.Where(label => label.Category != TagVocabulary.Scene).ShouldBe([new("Car", "audi"), new("Clothing", "hat"), new("Colour", "red"), new("Object", "chair"), new("Object", "lake")]);
        labels.Where(label => label.Category == TagVocabulary.Scene).Select(label => label.Term)
            .ShouldBe(TagVocabulary.SceneStarters.Where(term => term is not "beach" and not "lake").Append("harbour").Order(StringComparer.Ordinal));
        daemon.TermsAsked.Select(page => page.Skip).ShouldBe([0, 500]);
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
}
