using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.Ai;
using AStarDev.PhotoManager.People;
using AStarDev.PhotoManager.PhotoIndex;
using AStarDev.PhotoManager.TestsUnit.PhotoIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AStarDev.PhotoManager.TestsUnit.People;

/// <summary>Groups faces with four-dimensional embeddings: faces near the same axis are the same person.</summary>
public sealed class PeopleStoreShould : IDisposable
{
    private static readonly DateTimeOffset Modified = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryPhotoDatabase temporary = new();
    private int photos;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private PeopleStore Store => new(temporary.Database);

    [Fact]
    public async Task group_each_persons_faces_and_leave_a_lone_face_ungrouped()
    {
        var anna = await FacesAsync(0, 3);
        var ben = await FacesAsync(1, 2);
        var stranger = await FacesAsync(2, 1);

        (await Store.GroupAsync(Token)).ShouldBe(new Ok<int, string>(6));

        var people = await PeopleAsync();
        people.Select(person => person.Faces).ShouldBe([3, 2]);
        (await PersonOfAsync(anna)).Distinct().ShouldHaveSingleItem().ShouldBe(people[0].Id);
        (await PersonOfAsync(ben)).Distinct().ShouldHaveSingleItem().ShouldBe(people[1].Id);
        (await PersonOfAsync(stranger)).ShouldBe([null]);
    }

    [Fact]
    public async Task keep_each_groups_id_when_grouping_again()
    {
        _ = await FacesAsync(0, 3);
        _ = await FacesAsync(1, 2);
        _ = await Store.GroupAsync(Token);
        var before = (await PeopleAsync()).Select(person => person.Id).ToList();

        var more = await FacesAsync(1, 2);
        _ = await Store.GroupAsync(Token);

        var after = await PeopleAsync();
        after.Select(person => person.Id).ShouldBe([before[1], before[0]]);
        (await PersonOfAsync(more)).Distinct().ShouldHaveSingleItem().ShouldBe(before[1]);
        (await Store.GroupAsync(Token)).ShouldBe(new Ok<int, string>(0));
    }

    [Fact]
    public async Task let_a_new_face_join_a_named_person_it_is_close_enough_to()
    {
        _ = await FacesAsync(0, 2);
        _ = await Store.GroupAsync(Token);
        var anna = (await PeopleAsync()).Single().Id;
        _ = await Store.NameAsync(anna, " Anna ", Token);

        var single = await FacesAsync(0, 1, offset: 0.3f);
        var far = await FacesAsync(1, 1);
        _ = await Store.GroupAsync(Token);

        (await PersonOfAsync(single)).ShouldBe([anna]);
        (await PersonOfAsync(far)).ShouldBe([null]);
        (await PeopleAsync()).Single().ShouldSatisfyAllConditions(person => person.Name.ShouldBe("Anna"), person => person.Faces.ShouldBe(3));
    }

    [Fact]
    public async Task merge_people_and_keep_them_together_when_grouping_again()
    {
        var anna = await FacesAsync(0, 2);
        _ = await FacesAsync(1, 2);
        _ = await Store.GroupAsync(Token);
        var people = await PeopleAsync();

        _ = await Store.MergeAsync(people[0].Id, [people[0].Id, people[1].Id], Token);
        _ = await FacesAsync(2, 1);
        _ = await Store.GroupAsync(Token);

        (await PeopleAsync()).ShouldHaveSingleItem().ShouldSatisfyAllConditions(person => person.Id.ShouldBe(people[0].Id), person => person.Faces.ShouldBe(4));
        (await PersonOfAsync(anna)).Distinct().ShouldBe([people[0].Id]);
    }

    [Fact]
    public async Task merge_two_people_given_the_same_name()
    {
        _ = await FacesAsync(0, 2);
        _ = await FacesAsync(1, 3);
        _ = await Store.GroupAsync(Token);
        var people = await PeopleAsync();
        _ = await Store.NameAsync(people[0].Id, "Anna", Token);

        (await Store.NameAsync(people[1].Id, "Anna", Token)).ShouldBe(new Ok<Guid, string>(people[0].Id));

        (await PeopleAsync()).ShouldHaveSingleItem().Faces.ShouldBe(5);
    }

    [Fact]
    public async Task split_faces_off_into_a_person_grouping_leaves_alone()
    {
        var faces = await FacesAsync(0, 4);
        _ = await Store.GroupAsync(Token);
        var anna = (await PeopleAsync()).Single().Id;

        var split = (await Store.SplitAsync([faces[0]], Token)).ShouldBeOfType<Ok<Guid, string>>().Value;
        _ = await FacesAsync(1, 1);
        _ = await Store.GroupAsync(Token);

        (await PeopleAsync()).Select(person => (person.Id, person.Faces)).ShouldBe([(anna, 3), (split, 1)]);
    }

    [Fact]
    public async Task never_group_a_face_marked_as_not_a_person_and_hide_ignored_people()
    {
        var faces = await FacesAsync(0, 3);
        _ = await FacesAsync(1, 2);
        _ = await Store.GroupAsync(Token);
        var people = await PeopleAsync();

        _ = await Store.NotAPersonAsync([faces[0]], Token);
        _ = await Store.IgnoreAsync([people[1].Id], Token);
        _ = await FacesAsync(1, 1);
        _ = await Store.GroupAsync(Token);

        (await PeopleAsync()).ShouldHaveSingleItem().ShouldSatisfyAllConditions(person => person.Id.ShouldBe(people[0].Id), person => person.Faces.ShouldBe(2));
        (await PersonOfAsync([faces[0]])).ShouldBe([null]);
        await using var context = temporary.Database.CreateContext();
        (await context.Faces.CountAsync(face => face.PersonId == people[1].Id, Token)).ShouldBe(3);
    }

    [Fact]
    public async Task regroup_unnamed_people_after_the_upgrade_without_user_action()
    {
        var chained = Guid.NewGuid();
        await SeedBeforeUpgradeAsync([new Person { Id = chained }], [Face(0, chained), Face(0, chained), Face(1, chained), Face(1, chained)]);

        (await Store.GroupAsync(Token)).ShouldBe(new Ok<int, string>(4));

        var people = await PeopleAsync();
        people.Select(person => person.Faces).ShouldBe([2, 2]);
        people.ShouldAllBe(person => person.Id != chained);
    }

    [Fact]
    public async Task leave_named_ignored_and_pinned_faces_alone_when_regrouping_after_the_upgrade()
    {
        Person anna = new() { Id = Guid.NewGuid(), Name = "Anna" }, ignored = new() { Id = Guid.NewGuid(), Ignored = true }, placed = new() { Id = Guid.NewGuid() }, chained = new() { Id = Guid.NewGuid() };
        PhotoFace[] kept = [Face(0, anna.Id), Face(0, anna.Id), Face(1, ignored.Id), Face(1, ignored.Id), Face(2, placed.Id, pinned: true), Face(2, placed.Id)];
        var loose = Face(2, chained.Id);
        await SeedBeforeUpgradeAsync([anna, ignored, placed, chained], [.. kept, loose]);

        _ = await temporary.MigratedAsync();

        await using var context = temporary.Database.CreateContext();
        (await context.Faces.Where(face => face.Id != loose.Id).Select(face => new { face.Id, face.PersonId, face.Pinned, face.Grouped }).ToListAsync(Token))
            .ShouldBe([.. kept.Select(face => new { face.Id, face.PersonId, face.Pinned, face.Grouped })], ignoreOrder: true);
        (await context.Faces.SingleAsync(face => face.Id == loose.Id, Token)).ShouldSatisfyAllConditions(face => face.PersonId.ShouldBeNull(), face => face.Grouped.ShouldBeFalse());
        (await context.People.Select(person => person.Id).ToListAsync(Token)).ShouldBe([anna.Id, ignored.Id, placed.Id], ignoreOrder: true);
    }

    [Fact]
    public async Task list_a_persons_faces_clearest_first()
    {
        var faces = await FacesAsync(0, 3);
        _ = await Store.GroupAsync(Token);
        var anna = (await PeopleAsync()).Single();

        var listed = (await Store.FacesAsync(anna.Id, Token)).ShouldBeOfType<Ok<IReadOnlyList<FaceSummary>, string>>().Value;

        listed.Select(face => face.Id).ShouldBe([faces[2], faces[1], faces[0]]);
        anna.Cover.Id.ShouldBe(faces[2]);
        listed[0].Path.ShouldBe("/photos/3.jpg");
    }

    public void Dispose() => temporary.Dispose();

    private async Task<List<Guid>> FacesAsync(int axis, int count, float offset = 0.1f)
    {
        var database = await temporary.MigratedAsync();
        await using var context = database.CreateContext();
        var ids = new List<Guid>();
        for (var index = 0; index < count; index++)
        {
            var number = ++photos;
            var photo = new Photo { ItemId = Guid.NewGuid(), RelativePath = $"Pictures/{number}.jpg", LocalPath = $"/photos/{number}.jpg", ModifiedUtc = Modified, FirstSeenUtc = Modified };
            var face = new PhotoFace
            {
                Id = Guid.NewGuid(), ItemId = photo.ItemId, Left = 0.1f, Top = 0.1f, Width = 0.2f, Height = 0.2f, Score = 0.9f, Sharpness = 100 + number,
                Embedding = Embedding.ToBytes(FaceClustersShould.Near(axis, offset + (index * 0.01f)))
            };
            _ = context.Photos.Add(photo);
            _ = context.Faces.Add(face);
            ids.Add(face.Id);
        }

        _ = await context.SaveChangesAsync(Token);

        return ids;
    }

    private PhotoFace Face(int axis, Guid personId, bool pinned = false)
    {
        var number = ++photos;

        return new PhotoFace
        {
            Id = Guid.NewGuid(), ItemId = Guid.NewGuid(), Left = 0.1f, Top = 0.1f, Width = 0.2f, Height = 0.2f, Score = 0.9f, Sharpness = 100 + number,
            Embedding = Embedding.ToBytes(FaceClustersShould.Near(axis, 0.1f + (number * 0.001f))), PersonId = personId, Pinned = pinned, Grouped = true
        };
    }

    /// <summary>Writes people and their already grouped faces into a database migrated only as far as the last release before the regroup.</summary>
    private async Task SeedBeforeUpgradeAsync(IReadOnlyCollection<Person> people, IReadOnlyCollection<PhotoFace> faces)
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(temporary.Database.Path)!);
        await using var context = temporary.Database.CreateContext();
        await context.GetService<IMigrator>().MigrateAsync("20261213222524_AddLastWallpaper", Token);
        context.People.AddRange(people);
        foreach (var face in faces)
        {
            _ = context.Photos.Add(new Photo { ItemId = face.ItemId, RelativePath = $"Pictures/{face.Id}.jpg", LocalPath = $"/photos/{face.Id}.jpg", ModifiedUtc = Modified, FirstSeenUtc = Modified });
            _ = context.Faces.Add(face);
        }

        _ = await context.SaveChangesAsync(Token);
    }

    private async Task<List<PersonSummary>> PeopleAsync() => (await Store.PeopleAsync(Token)) is Ok<IReadOnlyList<PersonSummary>, string> ok ? [.. ok.Value] : throw new InvalidOperationException(((Fail<IReadOnlyList<PersonSummary>, string>)await Store.PeopleAsync(Token)).Error);

    private async Task<List<Guid?>> PersonOfAsync(IReadOnlyCollection<Guid> faces)
    {
        await using var context = temporary.Database.CreateContext();

        return await context.Faces.Where(face => faces.Contains(face.Id)).Select(face => face.PersonId).ToListAsync(Token);
    }
}
