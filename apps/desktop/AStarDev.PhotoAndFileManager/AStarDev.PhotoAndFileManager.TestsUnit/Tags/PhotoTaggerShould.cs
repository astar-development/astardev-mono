using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Ai;
using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Tags;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Tags;

/// <summary>
/// Runs the tagger on five-dimensional embeddings: each label's text points along one axis, so a photo's similarity to a label is its component on that axis.
/// Labels without an axis point along the fifth, which no photo has. Beach and mountain are both scenes, so a photo between them splits the scene confidence.
/// </summary>
public sealed class PhotoTaggerShould : IAsyncLifetime
{
    private static readonly DateTimeOffset Modified = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly Dictionary<string, float[]> Axes = new()
    {
        ["a photo of a beach"] = [1, 0, 0, 0, 0], ["a photo of a dog"] = [0, 1, 0, 0, 0], ["a photo of something red"] = [0, 0, 1, 0, 0], ["a photo of a mountain"] = [0, 0, 0, 1, 0]
    };

    private readonly TemporaryPhotoDatabase temporary = new();
    private int textLoads;
    private PhotoTagger? tagger;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task store_each_tag_that_reaches_the_threshold_once_and_leave_out_less_sure_ones()
    {
        var sunny = await SeedAsync(1, [1, 0, 0, 0, 0]);
        var coast = await SeedAsync(2, [0.5f, 0, 0, 0.495f, 0]);
        _ = await SeedAsync(3, [0.2f, 0, 0, 0, 1]);

        await RunAsync();
        (await temporary.TagsAsync()).ShouldBe(["Pictures/1.jpg: Scene:beach", "Pictures/2.jpg: Scene:beach"]);
        await temporary.RemoveTagsAsync();
        await RunAsync();

        (await temporary.TagsAsync()).ShouldBeEmpty();
        var tags = await TagsAsync();
        tags.Single(tag => tag.ItemId == coast && tag.Term == "mountain").ShouldSatisfyAllConditions(tag => tag.Score.ShouldBe(0.33f, 0.01f), tag => tag.Sent.ShouldBeFalse());
        tags.Single(tag => tag.ItemId == coast && tag.Term == "beach").Score.ShouldBe(0.67f, 0.01f);
        tags.Single(tag => tag.ItemId == sunny).ShouldSatisfyAllConditions(tag => tag.Score.ShouldBe(1f, 0.01f), tag => tag.Sent.ShouldBeTrue());
        tags.Count.ShouldBe(3);
        textLoads.ShouldBe(1);
    }

    [Fact]
    public async Task remove_tags_the_raised_threshold_no_longer_accepts_and_store_them_again_when_it_drops()
    {
        _ = await SeedAsync(1, [0.5f, 0, 0, 0.495f, 0]);
        await RunAsync();

        _ = await new TagSettings(temporary.Database).SaveThresholdAsync(0.8f, Token);
        await RunAsync();

        (await temporary.TagsAsync()).ShouldBeEmpty();

        _ = await new TagSettings(temporary.Database).SaveThresholdAsync(0.6f, Token);
        await RunAsync();

        (await temporary.TagsAsync()).ShouldBe(["Pictures/1.jpg: Scene:beach"]);
    }

    [Fact]
    public async Task remove_a_rejected_tag_and_store_an_accepted_one_whatever_its_score()
    {
        _ = await SeedAsync(1, [0.5f, 0, 0, 0.495f, 0]);
        await RunAsync();

        await ReviewAsync("beach", TagReview.Rejected);
        await ReviewAsync("mountain", TagReview.Accepted);
        await RunAsync();

        (await temporary.TagsAsync()).ShouldBe(["Pictures/1.jpg: Scene:mountain"]);
    }

    [Fact]
    public async Task remove_the_tags_of_a_term_the_user_ignored()
    {
        _ = await SeedAsync(1, [0, 0.6f, 0.8f, 0, 0]);
        await RunAsync();

        (await temporary.TagsAsync()).ShouldBe(["Pictures/1.jpg: Colour:red Object:dog"]);
        await temporary.SetStatusAsync("dog", TermStatus.Ignored);
        await RunAsync();

        (await temporary.TagsAsync()).ShouldBe(["Pictures/1.jpg: Colour:red"]);
        (await TagsAsync()).Select(tag => tag.Term).ShouldBe(["red"]);
    }

    [Fact]
    public async Task keep_only_the_best_three_labels_of_a_category()
    {
        await AddTermsAsync(("Colour", "crimson"), ("Colour", "scarlet"), ("Colour", "maroon"));
        Axes["a photo of something crimson"] = Embedding.Normalise([0.02f, 0, 1, 0, 0]);
        Axes["a photo of something scarlet"] = Embedding.Normalise([0.03f, 0, 1, 0, 0]);
        Axes["a photo of something maroon"] = Embedding.Normalise([0.035f, 0, 1, 0, 0]);
        _ = await SeedAsync(1, [0, 0, 1, 0, 0]);

        await RunAsync();

        (await TagsAsync()).Where(tag => tag.Category == "Colour").Select(tag => tag.Term).ShouldBe(["crimson", "red", "scarlet"], ignoreOrder: true);
        (await TagsAsync()).ShouldAllBe(tag => tag.Score >= PhotoTagger.Floor);
    }

    [Fact]
    public async Task score_a_photo_again_only_when_its_embedding_or_the_vocabulary_changes()
    {
        var photo = await SeedAsync(1, [1, 0, 0, 0, 0]);
        await RunAsync();
        await using (var context = temporary.Database.CreateContext())
        {
            (await context.Photos.SingleAsync(row => row.ItemId == photo, Token)).TagVocabulary.ShouldNotBeNull();
            _ = await context.PhotoEmbeddings.Where(row => row.ItemId == photo).ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Vector, Embedding.ToBytes([0, 1, 0, 0, 0])), Token);
            _ = await context.Photos.Where(row => row.ItemId == photo).ExecuteUpdateAsync(setters => setters.SetProperty(row => row.TagVocabulary, (string?)null), Token);
        }

        await RunAsync();

        (await temporary.TagsAsync()).ShouldBe(["Pictures/1.jpg: Object:dog"]);
        textLoads.ShouldBe(1);
    }

    [Fact]
    public async Task tag_a_photo_that_is_not_on_disk()
    {
        _ = await SeedAsync(1, [1, 0, 0, 0, 0], onDisk: false);

        await RunAsync();

        (await temporary.TagsAsync()).ShouldBe(["Pictures/1.jpg: Scene:beach"]);
    }

    [Fact]
    public async Task keep_every_change_pending_when_it_cannot_be_stored()
    {
        _ = await SeedAsync(1, [1, 0, 0, 0, 0]);
        await temporary.RefuseTagsAsync(true);
        await RunAsync();
        (await TagsAsync()).ShouldHaveSingleItem().Sent.ShouldBeFalse();
        await temporary.RefuseTagsAsync(false);

        await RunAsync();

        (await temporary.TagsAsync()).ShouldBe(["Pictures/1.jpg: Scene:beach"]);
        (await TagsAsync()).ShouldHaveSingleItem().Sent.ShouldBeTrue();
    }

    public async ValueTask InitializeAsync()
    {
        _ = await temporary.MigratedAsync();
        await AddTermsAsync(("Object", "dog"), ("Colour", "red"));
    }

    public ValueTask DisposeAsync()
    {
        temporary.Dispose();

        return ValueTask.CompletedTask;
    }

    // Naming no file that is in the index adds the terms alone.
    private Task AddTermsAsync(params (string Category, string Text)[] terms) => temporary.TagAsync(Guid.NewGuid(), terms);

    private Task RunAsync()
        => (tagger ??= new PhotoTagger(temporary.Database, temporary.Classification, new ClassificationReady(), LoadText, new TagSettings(temporary.Database), TimeSpan.FromMinutes(5), TimeProvider.System, NullLogger<PhotoTagger>.Instance))
            .RunAsync(Token);

    private Task<Result<Func<string, float[]>, string>> LoadText(CancellationToken cancellationToken)
    {
        textLoads++;

        return Task.FromResult<Result<Func<string, float[]>, string>>(new Ok<Func<string, float[]>, string>(prompt => Axes.TryGetValue(prompt, out var axis) ? axis : [0, 0, 0, 0, 1]));
    }

    private async Task<Guid> SeedAsync(int number, float[] embedding, bool onDisk = true)
    {
        var database = await temporary.MigratedAsync();
        await using var context = database.CreateContext();
        var photo = new Photo
        {
            ItemId = Guid.NewGuid(), RelativePath = $"Pictures/{number}.jpg", LocalPath = onDisk ? $"/photos/{number}.jpg" : null, LocalHash = "hash-1", ModifiedUtc = Modified, FirstSeenUtc = Modified,
            ClipState = ProcessingState.Done, ClipVersion = ClipEmbeddingWorker.Version
        };
        _ = context.Photos.Add(photo);
        _ = context.PhotoEmbeddings.Add(new PhotoEmbedding { ItemId = photo.ItemId, Vector = Embedding.ToBytes(Embedding.Normalise(embedding)) });
        _ = await context.SaveChangesAsync(Token);

        return photo.ItemId;
    }

    private async Task ReviewAsync(string term, TagReview review)
    {
        await using var context = temporary.Database.CreateContext();
        _ = await context.PhotoTags.Where(tag => tag.Term == term).ExecuteUpdateAsync(setters => setters.SetProperty(tag => tag.Review, review), Token);
    }

    private async Task<List<PhotoTag>> TagsAsync()
    {
        await using var context = temporary.Database.CreateContext();

        return await context.PhotoTags.ToListAsync(Token);
    }
}
