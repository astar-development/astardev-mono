using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Ai;
using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.People;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Places;
using AStarDev.PhotoAndFileManager.Tags;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Classification;

/// <summary>The photo and file manager's own place, people and AI tags, stored in the background.</summary>
public sealed class OwnTagsShould : IDisposable
{
    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly ClassificationReady ready = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("place", "a.jpg: Place:spain")]
    [InlineData("people", "a.jpg: People:ada")]
    [InlineData("ai", "a.jpg: Scene:beach")]
    public async Task wait_until_the_terms_and_tags_are_copied(string kind, string expected)
    {
        await SeedAsync();
        var (store, interval) = (temporary.Classification, TimeSpan.FromMinutes(5));
        using BackgroundService service = kind switch
        {
            "place" => new PlaceTagSender(temporary.Database, store, ready, interval, TimeProvider.System, NullLogger<PlaceTagSender>.Instance),
            "people" => new PersonTagSender(temporary.Database, store, ready, interval, TimeProvider.System, NullLogger<PersonTagSender>.Instance),
            _ => new PhotoTagger(temporary.Database, store, ready, LoadText, new TagSettings(temporary.Database), interval, TimeProvider.System, NullLogger<PhotoTagger>.Instance)
        };

        await service.StartAsync(Token);
        await Task.Delay(300, Token);
        (await temporary.TagsAsync()).ShouldBeEmpty();
        ready.Set();
        for (var attempt = 0; attempt < 500 && (await temporary.TagsAsync()).Count == 0; attempt++) await Task.Delay(20, Token);
        await service.StopAsync(Token);

        (await temporary.TagsAsync()).ShouldBe([expected]);
    }

    public void Dispose() => temporary.Dispose();

    private static Task<Result<Func<string, float[]>, string>> LoadText(CancellationToken cancellationToken)
        => Task.FromResult<Result<Func<string, float[]>, string>>(new Ok<Func<string, float[]>, string>(prompt => prompt == "a photo of a beach" ? [1, 0] : [0, 1]));

    private async Task SeedAsync()
    {
        await using var context = (await temporary.MigratedAsync()).CreateContext();
        var photo = context.Photos.Add(new Photo { ItemId = Guid.NewGuid(), RelativePath = "a.jpg", Country = "Spain", ClipState = ProcessingState.Done }).Entity;
        var person = context.People.Add(new Person { Id = Guid.NewGuid(), Name = "Ada" }).Entity;
        _ = context.Faces.Add(new PhotoFace { Id = Guid.NewGuid(), ItemId = photo.ItemId, PersonId = person.Id });
        _ = context.PhotoEmbeddings.Add(new PhotoEmbedding { ItemId = photo.ItemId, Vector = Embedding.ToBytes([1, 0]) });
        _ = await context.SaveChangesAsync(Token);
    }
}
