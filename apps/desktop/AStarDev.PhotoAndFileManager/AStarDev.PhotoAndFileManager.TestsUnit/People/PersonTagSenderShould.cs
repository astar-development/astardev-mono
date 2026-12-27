using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Ai;
using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.People;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.PhotoAndFileManager.TestsUnit.People;

public sealed class PersonTagSenderShould : IDisposable
{
    private static readonly DateTimeOffset Modified = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryPhotoDatabase temporary = new();
    private int photos;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private PeopleStore Store => new(temporary.Database);

    [Fact]
    public async Task tag_each_photo_of_a_named_person_once()
    {
        _ = await PersonAsync(0, 2, "Anna");
        _ = await PersonAsync(1, 2, null);

        await RunAsync();

        (await temporary.TagsAsync()).ShouldBe(["Pictures/1.jpg: People:anna", "Pictures/2.jpg: People:anna"]);
        await temporary.RemoveTagsAsync();
        await RunAsync();
        (await temporary.TagsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task tag_a_photo_with_everyone_named_in_it()
    {
        _ = await PersonAsync(0, 1, "Anna");
        _ = await PersonAsync(1, 1, "Ben", samePhotoAs: 1);
        _ = await PersonAsync(0, 1, null, samePhotoAs: 1);

        await RunAsync();

        (await temporary.TagsAsync()).ShouldBe(["Pictures/1.jpg: People:anna People:ben"]);
    }

    [Fact]
    public async Task tag_a_photo_that_is_not_on_disk()
    {
        _ = await PersonAsync(0, 1, "Anna");
        await using (var context = temporary.Database.CreateContext())
        {
            _ = await context.Photos.ExecuteUpdateAsync(setters => setters.SetProperty(photo => photo.LocalPath, (string?)null), Token);
        }

        await RunAsync();

        (await temporary.TagsAsync()).ShouldBe(["Pictures/1.jpg: People:anna"]);
    }

    [Fact]
    public async Task move_the_photos_to_the_new_name_after_a_rename()
    {
        var anna = await PersonAsync(0, 2, "Anna");
        await RunAsync();

        _ = await Store.NameAsync(anna, "Annie", Token);
        await RunAsync();

        (await temporary.TagsAsync()).ShouldBe(["Pictures/1.jpg: People:annie", "Pictures/2.jpg: People:annie"]);
    }

    [Fact]
    public async Task untag_a_photo_whose_face_is_removed_and_everything_of_an_ignored_person()
    {
        var anna = await PersonAsync(0, 2, "Anna");
        var ben = await PersonAsync(1, 1, "Ben");
        await RunAsync();

        _ = await Store.NotAPersonAsync([(await FacesOfAsync(anna))[0]], Token);
        _ = await Store.IgnoreAsync([ben], Token);
        await RunAsync();

        (await temporary.TagsAsync()).ShouldBe(["Pictures/2.jpg: People:anna"]);
    }

    [Fact]
    public async Task keep_every_change_pending_when_it_cannot_be_stored()
    {
        var anna = await PersonAsync(0, 1, "Anna");
        await RunAsync();
        _ = await Store.NameAsync(anna, "Annie", Token);
        await temporary.RefuseTagsAsync(true);
        await RunAsync();
        (await temporary.TagsAsync()).ShouldBe(["Pictures/1.jpg: People:anna"]);
        await temporary.RefuseTagsAsync(false);

        await RunAsync();

        (await temporary.TagsAsync()).ShouldBe(["Pictures/1.jpg: People:annie"]);
    }

    public void Dispose() => temporary.Dispose();

    private Task RunAsync() => new PersonTagSender(temporary.Database, temporary.Classification, new ClassificationReady(), TimeSpan.FromMinutes(5), TimeProvider.System, NullLogger<PersonTagSender>.Instance).RunAsync(Token);

    private async Task<Guid> PersonAsync(int axis, int faces, string? name, int? samePhotoAs = null)
    {
        var database = await temporary.MigratedAsync();
        await using var context = database.CreateContext();
        var person = new Person { Id = Guid.NewGuid(), Name = name };
        _ = context.People.Add(person);
        for (var index = 0; index < faces; index++)
        {
            var itemId = samePhotoAs is { } number ? context.Photos.Local.FirstOrDefault(photo => photo.LocalPath == $"/photos/{number}.jpg")?.ItemId ?? await PhotoIdAsync(context, number) : NewPhoto(context);
            _ = context.Faces.Add(new PhotoFace { Id = Guid.NewGuid(), ItemId = itemId, PersonId = person.Id, Grouped = true, Embedding = Embedding.ToBytes(FaceClustersShould.Near(axis, 0.1f)) });
        }

        _ = await context.SaveChangesAsync(Token);

        return person.Id;
    }

    private Guid NewPhoto(PhotoIndexDbContext context)
    {
        var number = ++photos;
        var photo = new Photo { ItemId = Guid.NewGuid(), RelativePath = $"Pictures/{number}.jpg", LocalPath = $"/photos/{number}.jpg", ModifiedUtc = Modified, FirstSeenUtc = Modified };
        _ = context.Photos.Add(photo);

        return photo.ItemId;
    }

    private static Task<Guid> PhotoIdAsync(PhotoIndexDbContext context, int number)
        => context.Photos.Where(photo => photo.LocalPath == $"/photos/{number}.jpg").Select(photo => photo.ItemId).SingleAsync(Token);

    private async Task<List<Guid>> FacesOfAsync(Guid person)
        => [.. ((Ok<IReadOnlyList<FaceSummary>, string>)await Store.FacesAsync(person, Token)).Value.OrderBy(face => face.Path).Select(face => face.Id)];
}
