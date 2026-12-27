using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.People;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Integration;

/// <summary>Groups real faces from the public-domain Apollo 11 photos found with the real models.</summary>
public sealed class PeopleGroupingShould : IDisposable
{
    private static readonly DateTimeOffset Modified = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryPhotoDatabase temporary = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task put_each_astronauts_faces_together_and_leave_the_one_seen_once_alone()
    {
        var crew = (await AddAsync("crew.jpg")).OrderBy(face => face.Left).ToList();
        var armstrong = (await AddAsync("armstrong.jpg")).Concat(await AddAsync("armstrong-pose.jpg")).ToList();
        var aldrin = await AddAsync("aldrin.jpg");

        _ = await new PeopleStore(temporary.Database).GroupAsync(Token);

        await using var context = temporary.Database.CreateContext();
        var people = await context.Faces.ToDictionaryAsync(face => face.Id, face => face.PersonId, Token);
        armstrong.Append(crew[0]).Select(face => people[face.Id]).Distinct().ShouldHaveSingleItem().ShouldNotBeNull();
        aldrin.Append(crew[2]).Select(face => people[face.Id]).Distinct().ShouldHaveSingleItem().ShouldNotBeNull();
        people[crew[0].Id].ShouldNotBe(people[crew[2].Id]);
        people[crew[1].Id].ShouldBeNull();
    }

    public void Dispose() => temporary.Dispose();

    private async Task<List<PhotoFace>> AddAsync(string fixture)
    {
        var faces = await FaceModelShould.FacesAsync(fixture);
        var database = await temporary.MigratedAsync();
        await using var context = database.CreateContext();
        var photo = new Photo { ItemId = Guid.NewGuid(), RelativePath = fixture, LocalPath = RealModels.Fixture(fixture), ModifiedUtc = Modified, FirstSeenUtc = Modified };
        _ = context.Photos.Add(photo);
        foreach (var face in faces) face.ItemId = photo.ItemId;
        context.Faces.AddRange(faces);
        _ = await context.SaveChangesAsync(Token);

        return faces;
    }
}
