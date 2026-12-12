using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.Ai;
using AStarDev.PhotoManager.People;
using AStarDev.PhotoManager.PhotoIndex;
using AStarDev.PhotoManager.TestsUnit.Daemon;
using AStarDev.PhotoManager.TestsUnit.PhotoIndex;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.PhotoManager.TestsUnit.People;

public sealed class PersonTagSenderShould : IDisposable
{
    private static readonly DateTimeOffset Modified = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly FakeDaemon daemon = new();
    private int photos;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private PeopleStore Store => new(temporary.Database);

    [Fact]
    public async Task tag_each_photo_of_a_named_person_once()
    {
        var anna = await PersonAsync(0, 2, "Anna");
        _ = await PersonAsync(1, 2, null);

        await RunAsync();
        await RunAsync();

        daemon.Sent.ShouldHaveSingleItem().ShouldBeOfType<TagFilesByPath>().Files.Select(Describe).ShouldBe(["/photos/1.jpg: People:Anna", "/photos/2.jpg: People:Anna"], ignoreOrder: true);
        anna.ShouldNotBe(Guid.Empty);
    }

    [Fact]
    public async Task tag_a_photo_with_everyone_named_in_it()
    {
        _ = await PersonAsync(0, 1, "Anna");
        _ = await PersonAsync(1, 1, "Ben", samePhotoAs: 1);
        _ = await PersonAsync(0, 1, null, samePhotoAs: 1);

        await RunAsync();

        daemon.Sent.ShouldHaveSingleItem().ShouldBeOfType<TagFilesByPath>().Files.Select(Describe).ShouldBe(["/photos/1.jpg: People:Anna People:Ben"]);
    }

    [Fact]
    public async Task move_the_photos_to_the_new_name_after_a_rename()
    {
        var anna = await PersonAsync(0, 2, "Anna");
        await RunAsync();
        daemon.Sent.Clear();

        _ = await Store.NameAsync(anna, "Annie", Token);
        await RunAsync();

        daemon.Sent[0].ShouldBeOfType<UntagFilesByPath>().Files.Select(Describe).ShouldBe(["/photos/1.jpg: People:Anna", "/photos/2.jpg: People:Anna"], ignoreOrder: true);
        daemon.Sent[1].ShouldBeOfType<TagFilesByPath>().Files.Select(Describe).ShouldBe(["/photos/1.jpg: People:Annie", "/photos/2.jpg: People:Annie"], ignoreOrder: true);
        daemon.Sent.Count.ShouldBe(2);
    }

    [Fact]
    public async Task untag_a_photo_whose_face_is_removed_and_everything_of_an_ignored_person()
    {
        var anna = await PersonAsync(0, 2, "Anna");
        var ben = await PersonAsync(1, 1, "Ben");
        await RunAsync();
        daemon.Sent.Clear();

        _ = await Store.NotAPersonAsync([(await FacesOfAsync(anna))[0]], Token);
        _ = await Store.IgnoreAsync([ben], Token);
        await RunAsync();

        daemon.Sent.ShouldHaveSingleItem().ShouldBeOfType<UntagFilesByPath>().Files.Select(Describe).ShouldBe(["/photos/1.jpg: People:Anna", "/photos/3.jpg: People:Ben"], ignoreOrder: true);
        daemon.Sent.Clear();
        await RunAsync();
        daemon.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task send_a_photo_again_while_cloudsync_does_not_know_its_file_yet()
    {
        _ = await PersonAsync(0, 2, "Anna");
        daemon.NotYetKnown.Add("/photos/2.jpg");
        await RunAsync();
        daemon.NotYetKnown.Clear();
        daemon.Sent.Clear();

        await RunAsync();

        daemon.Sent.ShouldHaveSingleItem().ShouldBeOfType<TagFilesByPath>().Files.Select(Describe).ShouldBe(["/photos/2.jpg: People:Anna"]);
    }

    [Fact]
    public async Task send_nothing_while_cloudsync_is_down_and_everything_once_it_is_back()
    {
        _ = await PersonAsync(0, 1, "Anna");
        daemon.Reachable = false;
        await RunAsync();
        daemon.Sent.ShouldBeEmpty();

        daemon.Reachable = true;
        await RunAsync();

        daemon.Sent.ShouldHaveSingleItem().ShouldBeOfType<TagFilesByPath>();
    }

    public void Dispose() => temporary.Dispose();

    private static string Describe(PathTags file) => $"{file.Path}: {string.Join(' ', file.Tags.Select(tag => $"{tag.Category}:{tag.Text}"))}";

    private Task RunAsync() => new PersonTagSender(temporary.Database, () => daemon, TimeSpan.FromMinutes(5), TimeProvider.System, NullLogger<PersonTagSender>.Instance).RunAsync(Token);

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
        => Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleAsync(context.Photos.Where(photo => photo.LocalPath == $"/photos/{number}.jpg").Select(photo => photo.ItemId), Token);

    private async Task<List<Guid>> FacesOfAsync(Guid person)
        => [.. ((Ok<IReadOnlyList<FaceSummary>, string>)await Store.FacesAsync(person, Token)).Value.OrderBy(face => face.Path).Select(face => face.Id)];
}
