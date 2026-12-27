using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Ai;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.People;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Avalonia;
using Avalonia.Media;

namespace AStarDev.PhotoAndFileManager.TestsUnit.People;

public sealed class PeopleViewModelShould : IDisposable
{
    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);
    private static readonly DateTimeOffset Modified = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly List<Guid> rendered = [];
    private int photos;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task show_a_card_per_person_most_faces_first_and_save_a_name()
    {
        var people = await GroupedAsync((0, 2), (1, 3));

        await people.RefreshCommand.ExecuteAsync(null);
        people.People.Select(card => card.FacesText).ShouldBe(["3 faces", "2 faces"]);

        people.People[1].Name = "Anna";
        await people.People[1].Renaming;
        await people.RefreshCommand.ExecuteAsync(null);

        people.People.Select(card => card.Name).ShouldBe(["", "Anna"]);
    }

    [Fact]
    public async Task merge_the_selected_people_into_the_named_one()
    {
        var people = await GroupedAsync((0, 2), (1, 3));
        await people.RefreshCommand.ExecuteAsync(null);
        people.People[1].Name = "Anna";
        await people.People[1].Renaming;
        await people.RefreshCommand.ExecuteAsync(null);

        foreach (var card in people.People) card.IsSelected = true;
        await people.MergeCommand.ExecuteAsync(null);

        people.People.ShouldHaveSingleItem().ShouldSatisfyAllConditions(card => card.Name.ShouldBe("Anna"), card => card.FacesText.ShouldBe("5 faces"));
    }

    [Fact]
    public async Task split_selected_faces_off_an_opened_person()
    {
        var people = await GroupedAsync((0, 3));
        await people.RefreshCommand.ExecuteAsync(null);
        await people.OpenCommand.ExecuteAsync(people.People[0]);
        people.IsPersonOpen.ShouldBeTrue();

        people.Faces[0].IsSelected = true;
        await people.SplitOffCommand.ExecuteAsync(null);
        people.Faces.Count.ShouldBe(2);

        await people.CloseCommand.ExecuteAsync(null);
        people.IsPersonOpen.ShouldBeFalse();
        people.People.Select(card => card.FacesText).ShouldBe(["2 faces", "1 face"]);
    }

    [Fact]
    public async Task render_a_cards_face_once()
    {
        var people = await GroupedAsync((0, 2));
        await people.RefreshCommand.ExecuteAsync(null);

        await people.ShowFaceAsync(people.People[0]);
        await people.ShowFaceAsync(people.People[0]);

        people.People[0].Face.ShouldNotBeNull();
        rendered.ShouldBe([people.People[0].Cover.Id]);
    }

    [Fact]
    public async Task say_when_there_is_nobody_yet()
    {
        _ = await temporary.MigratedAsync();
        var people = ViewModel();

        await people.RefreshCommand.ExecuteAsync(null);

        people.MessageText.ShouldBe("No people yet: faces are grouped once they have all been found.");
    }

    public void Dispose() => temporary.Dispose();

    private PeopleViewModel ViewModel()
        => new(new PeopleStore(temporary.Database), English, CultureInfo.GetCultureInfo("en-GB"), _ => new FakeImage(), face =>
        {
            rendered.Add(face.Id);

            return Option.Some(new byte[] { 1 });
        }, action => action());

    private async Task<PeopleViewModel> GroupedAsync(params (int Axis, int Count)[] people)
    {
        var database = await temporary.MigratedAsync();
        await using (var context = database.CreateContext())
        {
            foreach (var (axis, count) in people)
            {
                for (var index = 0; index < count; index++)
                {
                    var number = ++photos;
                    var photo = new Photo { ItemId = Guid.NewGuid(), RelativePath = $"Pictures/{number}.jpg", LocalPath = $"/photos/{number}.jpg", ModifiedUtc = Modified, FirstSeenUtc = Modified };
                    _ = context.Photos.Add(photo);
                    _ = context.Faces.Add(new PhotoFace
                    {
                        Id = Guid.NewGuid(), ItemId = photo.ItemId, Width = 0.2f, Height = 0.2f, Sharpness = number, Embedding = Embedding.ToBytes(FaceClustersShould.Near(axis, 0.1f + (index * 0.01f)))
                    });
                }
            }

            _ = await context.SaveChangesAsync(Token);
        }

        _ = await new PeopleStore(database).GroupAsync(Token);

        return ViewModel();
    }

    private sealed class FakeImage : IImage
    {
        public Size Size => new(1, 1);

        public void Draw(DrawingContext context, Rect sourceRect, Rect destRect)
        {
        }
    }
}
