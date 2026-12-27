using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;

public sealed class PhotoMarkStoreShould : IDisposable
{
    private static readonly Guid First = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Second = Guid.Parse("00000000-0000-0000-0000-000000000002");

    private readonly TemporaryPhotoDatabase temporary = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task store_a_favourite_and_read_it_back()
    {
        var store = new PhotoMarkStore(temporary.Database);

        (await store.SetFavouriteAsync(First, true, Token)).ShouldBeOfType<Ok<Unit, string>>();

        (await FavouritesAsync(store)).ShouldBe([First]);
        (await NeverShownAsync(store)).ShouldBeEmpty();
    }

    [Fact]
    public async Task clear_a_favourite_and_drop_the_empty_mark()
    {
        var store = new PhotoMarkStore(temporary.Database);
        _ = await store.SetFavouriteAsync(First, true, Token);

        (await store.SetFavouriteAsync(First, false, Token)).ShouldBeOfType<Ok<Unit, string>>();

        (await FavouritesAsync(store)).ShouldBeEmpty();
        await using var context = temporary.Database.CreateContext();
        (await context.PhotoMarks.CountAsync(Token)).ShouldBe(0);
    }

    [Fact]
    public async Task keep_never_show_apart_from_favourite()
    {
        var store = new PhotoMarkStore(temporary.Database);
        _ = await store.SetFavouriteAsync(First, true, Token);

        _ = await store.SetNeverShowAsync(First, true, Token);
        _ = await store.SetNeverShowAsync(Second, true, Token);
        _ = await store.SetNeverShowAsync(Second, false, Token);

        (await FavouritesAsync(store)).ShouldBe([First]);
        (await NeverShownAsync(store)).ShouldBe([First]);
    }

    [Fact]
    public async Task keep_the_marks_when_the_photo_index_drops_and_relists_the_photo()
    {
        var store = new PhotoMarkStore(temporary.Database);
        _ = await temporary.MigratedAsync();
        await using (var context = temporary.Database.CreateContext())
        {
            _ = context.Photos.Add(new Photo { ItemId = First, RelativePath = "a.jpg" });
            _ = await context.SaveChangesAsync(Token);
        }

        _ = await store.SetFavouriteAsync(First, true, Token);
        _ = await store.SetNeverShowAsync(First, true, Token);
        await using (var context = temporary.Database.CreateContext())
        {
            _ = await context.Photos.ExecuteDeleteAsync(Token);
            _ = context.Photos.Add(new Photo { ItemId = First, RelativePath = "moved/a.jpg" });
            _ = await context.SaveChangesAsync(Token);
        }

        (await FavouritesAsync(store)).ShouldBe([First]);
        (await NeverShownAsync(store)).ShouldBe([First]);
    }

    public void Dispose() => temporary.Dispose();

    private static async Task<IReadOnlySet<Guid>> FavouritesAsync(PhotoMarkStore store)
        => (await store.FavouritesAsync(Token)).ShouldBeOfType<Ok<IReadOnlySet<Guid>, string>>().Value;

    private static async Task<IReadOnlySet<Guid>> NeverShownAsync(PhotoMarkStore store)
        => (await store.NeverShownAsync(Token)).ShouldBeOfType<Ok<IReadOnlySet<Guid>, string>>().Value;
}
