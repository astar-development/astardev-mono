using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Places;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Places;

public sealed class PlaceTagSenderShould : IDisposable
{
    private readonly TemporaryPhotoDatabase temporary = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task tag_each_photo_with_its_country_and_town_in_the_place_category_once()
    {
        await SeedAsync(Row(1, "Málaga", "Spain"), Row(2, "Paris", "France"), Row(3, null, null), Row(4, "Lyon", "France", onDisk: false));

        await RunAsync();

        (await temporary.TagsAsync()).ShouldBe(["Pictures/1.jpg: Place:málaga Place:spain", "Pictures/2.jpg: Place:france Place:paris", "Pictures/4.jpg: Place:france Place:lyon"]);
        await temporary.RemoveTagsAsync();
        await RunAsync();
        (await temporary.TagsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task remove_the_old_place_and_add_the_new_one_when_a_location_changes()
    {
        await SeedAsync(Row(1, "Málaga", "Spain"), Row(2, "Paris", "France"));
        await RunAsync();
        await ChangeAsync(1, "Seville", "Spain");
        await ChangeAsync(2, null, null);

        await RunAsync();

        (await temporary.TagsAsync()).ShouldBe(["Pictures/1.jpg: Place:seville Place:spain"]);
    }

    [Fact]
    public async Task tag_more_photos_than_one_batch_holds()
    {
        await SeedAsync([.. Enumerable.Range(1, PlaceTagSender.BatchSize + 1).Select(number => Row(number, "Paris", "France"))]);

        await RunAsync();

        (await temporary.TagsAsync()).Count.ShouldBe(PlaceTagSender.BatchSize + 1);
    }

    [Fact]
    public async Task keep_every_change_pending_when_it_cannot_be_stored()
    {
        await SeedAsync(Row(1, "Málaga", "Spain"));
        await RunAsync();
        await ChangeAsync(1, "Paris", "France");
        await temporary.RefuseTagsAsync(true);
        await RunAsync();
        (await temporary.TagsAsync()).ShouldBe(["Pictures/1.jpg: Place:málaga Place:spain"]);
        await temporary.RefuseTagsAsync(false);

        await RunAsync();

        (await temporary.TagsAsync()).ShouldBe(["Pictures/1.jpg: Place:france Place:paris"]);
    }

    public void Dispose() => temporary.Dispose();

    private static Photo Row(int number, string? town, string? country, bool onDisk = true) => new()
    {
        ItemId = new Guid($"00000000-0000-0000-0000-{number:D12}"),
        AccountName = "Home",
        RelativePath = $"Pictures/{number}.jpg",
        LocalPath = onDisk ? $"/photos/{number}.jpg" : null,
        Town = town,
        Region = town is null ? null : "Region",
        Country = country
    };

    private async Task SeedAsync(params Photo[] photos)
    {
        _ = await temporary.MigratedAsync();
        await using var context = temporary.Database.CreateContext();
        context.Photos.AddRange(photos);
        _ = await context.SaveChangesAsync(Token);
    }

    private async Task ChangeAsync(int number, string? town, string? country)
    {
        await using var context = temporary.Database.CreateContext();
        var photo = await context.Photos.FindAsync([new Guid($"00000000-0000-0000-0000-{number:D12}")], Token);
        (photo!.Town, photo.Country) = (town, country);
        _ = await context.SaveChangesAsync(Token);
    }

    private Task RunAsync() => new PlaceTagSender(temporary.Database, temporary.Classification, new ClassificationReady(), TimeSpan.FromMinutes(5), TimeProvider.System, NullLogger<PlaceTagSender>.Instance).RunAsync(Token);
}
