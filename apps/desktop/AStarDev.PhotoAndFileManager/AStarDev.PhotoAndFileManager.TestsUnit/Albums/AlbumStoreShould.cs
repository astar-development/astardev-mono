using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Albums;
using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.Cleanup;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Albums;

public sealed class AlbumStoreShould : IDisposable
{
    private static readonly Guid Ada = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid Bob = Guid.Parse("00000000-0000-0000-0000-00000000000b");
    private static readonly Guid Beach = Guid.Parse("00000000-0000-0000-0000-0000000000be");

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly FakeTimeProvider time = new(new DateTimeOffset(2026, 7, 14, 9, 0, 0, TimeSpan.Zero));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<int, string> Rules => new(RuleCases.Select((rule, index) => (index, rule.Expected)));

    private static readonly (string Expected, AlbumRules Rules)[] RuleCases =
    [
        ("dated", new AlbumRules(From: new DateOnly(2024, 1, 1), To: new DateOnly(2024, 12, 31))),
        ("dated", new AlbumRules(OnThisDay: true)),
        ("malaga", new AlbumRules(Place: "SPAIN")),
        ("ada", new AlbumRules(PersonId: Ada)),
        ("beach", new AlbumRules(TermId: Beach)),
        ("beach", new AlbumRules(Category: "Place")),
        ("favourite", new AlbumRules(FavouritesOnly: true)),
        ("pixel", new AlbumRules(Camera: "pixel")),
        ("bob", new AlbumRules(AccountId: Bob)),
        ("pixel", new AlbumRules(MinimumMegapixels: 12))
    ];

    [Theory]
    [MemberData(nameof(Rules))]
    public async Task hold_only_the_photos_a_rule_matches(int rule, string expected)
    {
        var rules = RuleCases[rule].Rules;
        await SeedLibraryAsync();
        var store = Store();

        var id = Ok(await store.CreateAsync("Album", rules, [], Token));

        (await NamesAsync(store, id)).ShouldBe([expected]);
    }

    [Fact]
    public async Task combine_rules_with_and_and_leave_out_clutter()
    {
        await SeedLibraryAsync();
        var screenshot = await SeedAsync("screenshot", photo => (photo.AccountId, photo.ScreenshotRule) = (Bob, ScreenshotRule.Name));
        var store = Store();

        var both = Ok(await store.CreateAsync("Bob", new AlbumRules(AccountId: Bob), [], Token));
        var tidy = Ok(await store.CreateAsync("Bob, tidy", new AlbumRules(AccountId: Bob, NotClutter: true), [], Token));
        var none = Ok(await store.CreateAsync("Bob in Spain", new AlbumRules(AccountId: Bob, Place: "Spain"), [], Token));

        (await NamesAsync(store, both)).ShouldBe(["bob", "screenshot"], ignoreOrder: true);
        (await NamesAsync(store, tidy)).ShouldBe(["bob"]);
        (await NamesAsync(store, none)).ShouldBeEmpty();
        screenshot.ShouldNotBeNull();
    }

    [Fact]
    public async Task add_and_leave_out_photos_by_hand_whatever_the_rules_say()
    {
        var photos = await SeedLibraryAsync();
        var store = Store();
        var id = Ok(await store.CreateAsync("Holiday", new AlbumRules(Place: "Spain"), [photos["bob"].ItemId], Token));

        _ = await store.SetIncludedAsync(id, [photos["malaga"].ItemId], false, Token);
        _ = await store.SetIncludedAsync(id, [photos["pixel"].ItemId], true, Token);

        (await NamesAsync(store, id)).ShouldBe(["bob", "pixel"], ignoreOrder: true);
    }

    [Fact]
    public async Task follow_an_event_or_a_trip()
    {
        var photos = await SeedLibraryAsync();
        await using (var context = temporary.Database.CreateContext())
        {
            context.Trips.Add(new PhotoTrip { Id = 7, Start = new DateTime(2020, 1, 1), End = new DateTime(2020, 1, 3) });
            context.Events.AddRange(new PhotoEvent { Id = 1, TripId = 7 }, new PhotoEvent { Id = 2, TripId = 7 }, new PhotoEvent { Id = 3 });
            _ = await context.SaveChangesAsync(Token);
            foreach (var (name, eventId) in new[] { ("ada", 1L), ("bob", 2L), ("pixel", 3L) })
            {
                _ = await context.Photos.Where(photo => photo.ItemId == photos[name].ItemId).ExecuteUpdateAsync(setters => setters.SetProperty(photo => photo.EventId, eventId), Token);
            }
        }

        var store = Store();
        var oneEvent = Ok(await store.CreateAsync("Event", new AlbumRules(EventId: 3), [], Token));
        var trip = Ok(await store.CreateAsync("Trip", new AlbumRules(TripId: 7), [], Token));

        (await NamesAsync(store, oneEvent)).ShouldBe(["pixel"]);
        (await NamesAsync(store, trip)).ShouldBe(["ada", "bob"], ignoreOrder: true);
    }

    [Fact]
    public async Task hold_only_hand_picked_photos_without_rules()
    {
        var photos = await SeedLibraryAsync();
        var store = Store();

        var id = Ok(await store.CreateAsync("Picks", new AlbumRules(), [photos["ada"].ItemId], Token));

        (await NamesAsync(store, id)).ShouldBe(["ada"]);
    }

    [Fact]
    public async Task follow_the_tags_and_leave_out_a_term_the_user_ignored()
    {
        _ = await temporary.MigratedAsync();
        await temporary.TagAsync((await SeedAsync("a", _ => { })).ItemId, ("Place", "paris"));
        var term = (await temporary.Classification.TermsAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<Term>, ClassificationError>>().Value.Single();
        var store = Store();
        _ = Ok(await store.CreateAsync("By category", new AlbumRules(Category: "place"), [], Token));
        _ = Ok(await store.CreateAsync("By term", new AlbumRules(TermId: term.Id), [], Token));
        async Task<List<int>> CountsAsync() => [.. Ok(await store.ListAsync(Token)).Select(album => album.Count)];

        var first = await CountsAsync();
        await temporary.TagAsync((await SeedAsync("b", _ => { })).ItemId, ("Scene", "snow"));
        await temporary.TagAsync((await temporary.PhotosAsync())[1].ItemId, ("Place", "paris"));
        var tagged = await CountsAsync();
        await temporary.RemoveTagsAsync();
        var untagged = await CountsAsync();
        await temporary.TagAsync((await temporary.PhotosAsync())[0].ItemId, ("Place", "paris"));
        await temporary.SetStatusAsync("paris", TermStatus.Ignored);

        (first, tagged, untagged).ShouldSatisfyAllConditions(counts => counts.first.ShouldBe([1, 1]), counts => counts.tagged.ShouldBe([2, 2]), counts => counts.untagged.ShouldBe([0, 0]));
        (await CountsAsync()).ShouldBe([0, 0]);
    }

    [Fact]
    public async Task cache_each_count_and_count_again_when_the_index_changes()
    {
        _ = await SeedLibraryAsync();
        var store = Store();
        _ = Ok(await store.CreateAsync("Spain", new AlbumRules(Place: "Spain"), [], Token));
        var before = Ok(await store.ListAsync(Token)).Single().Count;

        _ = await SeedAsync("nerja", photo => photo.Country = "Spain");
        var after = Ok(await store.ListAsync(Token)).Single();

        (before, after.Count, after.Name).ShouldBe((1, 2, "Spain"));
    }

    [Fact]
    public async Task update_and_delete_an_album()
    {
        _ = await SeedLibraryAsync();
        var store = Store();
        var id = Ok(await store.CreateAsync("Spain", new AlbumRules(Place: "Spain"), [], Token));

        _ = await store.UpdateAsync(id, "Bob's", new AlbumRules(AccountId: Bob), Token);
        var updated = Ok(await store.ListAsync(Token)).Single();
        _ = await store.DeleteAsync(id, Token);

        (updated.Name, updated.Rules, updated.Count).ShouldBe(("Bob's", new AlbumRules(AccountId: Bob), 1));
        Ok(await store.ListAsync(Token)).ShouldBeEmpty();
    }

    public void Dispose() => temporary.Dispose();

    private static T Ok<T>(Result<T, string> result) => result.ShouldBeOfType<Ok<T, string>>().Value;

    private AlbumStore Store() => new(temporary.Database, time);

    private static async Task<IReadOnlyList<string>> NamesAsync(AlbumStore store, long id)
        => [.. Ok(await store.PhotosAsync(id, 0, 100, Token)).Select(photo => Path.GetFileNameWithoutExtension(photo.RelativePath))];

    // Each photo matches exactly one rule of the theory, by its name.
    private async Task<Dictionary<string, Photo>> SeedLibraryAsync()
    {
        var photos = new Dictionary<string, Photo>
        {
            ["dated"] = await SeedAsync("dated", photo => photo.DateTaken = new DateTime(2024, 7, 14, 10, 0, 0)),
            ["malaga"] = await SeedAsync("malaga", photo => (photo.Town, photo.Country) = ("Málaga", "Spain")),
            ["ada"] = await SeedAsync("party/ada", _ => { }),
            ["beach"] = await SeedAsync("beach", _ => { }),
            ["favourite"] = await SeedAsync("favourite", _ => { }),
            ["pixel"] = await SeedAsync("pixel", photo => (photo.CameraModel, photo.Width, photo.Height) = ("Pixel 8", 4000, 3000)),
            ["bob"] = await SeedAsync("bob", photo => photo.AccountId = Bob)
        };
        await using var context = temporary.Database.CreateContext();
        _ = context.People.Add(new Person { Id = Ada, Name = "Ada" });
        _ = context.Faces.Add(new PhotoFace { Id = Guid.NewGuid(), ItemId = photos["ada"].ItemId, PersonId = Ada });
        _ = context.PhotoMarks.Add(new PhotoMark { ItemId = photos["favourite"].ItemId, Favourite = true });
        var (place, scene) = (new Category(Guid.NewGuid(), "Place"), new Category(Guid.NewGuid(), "Scene"));
        context.Categories.AddRange(place, scene);
        var (ignored, other) = (new Term(Guid.NewGuid(), "ignored", place.Id, TermSource.User, TermStatus.Ignored), new Term(Guid.NewGuid(), "snow", scene.Id, TermSource.User, TermStatus.Active));
        var beach = new Term(Beach, "beach", place.Id, TermSource.User, TermStatus.Active);
        context.Terms.AddRange(beach, ignored, other);
        context.FileTags.AddRange(new FileTag { FileKey = photos["beach"].FileKey, Term = beach }, new FileTag { FileKey = photos["ada"].FileKey, Term = ignored }, new FileTag { FileKey = photos["ada"].FileKey, Term = other });
        _ = await context.SaveChangesAsync(Token);

        return photos;
    }

    private async Task<Photo> SeedAsync(string name, Action<Photo> change)
    {
        var database = await temporary.MigratedAsync();
        var photo = new Photo
        {
            ItemId = Guid.NewGuid(), AccountId = Ada, AccountName = "Ada", RelativePath = $"{name}.jpg", DateTaken = new DateTime(2020, 1, 1, 12, 0, 0), DateTakenEstimated = false,
            MetadataState = ProcessingState.Done
        };
        change(photo);
        await using var context = database.CreateContext();
        _ = context.Photos.Add(photo);
        _ = await context.SaveChangesAsync(Token);

        return photo;
    }
}
