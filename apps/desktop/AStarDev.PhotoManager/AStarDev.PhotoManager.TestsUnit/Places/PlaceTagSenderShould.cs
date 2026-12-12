using AStarDev.CloudSync.IPC;
using AStarDev.PhotoManager.PhotoIndex;
using AStarDev.PhotoManager.Places;
using AStarDev.PhotoManager.TestsUnit.Daemon;
using AStarDev.PhotoManager.TestsUnit.PhotoIndex;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.PhotoManager.TestsUnit.Places;

public sealed class PlaceTagSenderShould : IDisposable
{
    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly FakeDaemon daemon = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task send_each_photos_country_and_town_in_the_place_category_once()
    {
        await SeedAsync(Row(1, "Málaga", "Spain"), Row(2, "Paris", "France"), Row(3, null, null), Row(4, "Lyon", "France", localPath: null));

        await SendAsync();
        await SendAsync();

        var tagged = daemon.Sent.ShouldHaveSingleItem().ShouldBeOfType<TagFilesByPath>();
        tagged.Files.Select(file => (file.Path, Tags(file))).ShouldBe([("/photos/1.jpg", "Place:Spain Place:Málaga"), ("/photos/2.jpg", "Place:France Place:Paris")], ignoreOrder: true);
    }

    [Fact]
    public async Task remove_the_old_place_and_add_the_new_one_when_a_location_changes()
    {
        await SeedAsync(Row(1, "Málaga", "Spain"), Row(2, "Paris", "France"));
        await SendAsync();
        await ChangeAsync(1, "Seville", "Spain");
        await ChangeAsync(2, null, null);
        daemon.Sent.Clear();

        await SendAsync();

        var untagged = daemon.Sent[0].ShouldBeOfType<UntagFilesByPath>();
        untagged.Files.Select(file => (file.Path, Tags(file))).ShouldBe([("/photos/1.jpg", "Place:Málaga"), ("/photos/2.jpg", "Place:France Place:Paris")], ignoreOrder: true);
        var tagged = daemon.Sent[1].ShouldBeOfType<TagFilesByPath>();
        tagged.Files.Select(file => (file.Path, Tags(file))).ShouldBe([("/photos/1.jpg", "Place:Seville")]);
        daemon.Sent.Count.ShouldBe(2);
    }

    [Fact]
    public async Task send_a_photo_again_while_cloudsync_does_not_know_its_file_yet()
    {
        await SeedAsync(Row(1, "Málaga", "Spain"), Row(2, "Paris", "France"));
        daemon.NotYetKnown.Add("/photos/2.jpg");
        await SendAsync();
        daemon.NotYetKnown.Clear();
        daemon.Sent.Clear();

        await SendAsync();

        daemon.Sent.ShouldHaveSingleItem().ShouldBeOfType<TagFilesByPath>().Files.ShouldHaveSingleItem().Path.ShouldBe("/photos/2.jpg");
    }

    [Fact]
    public async Task keep_everything_to_send_when_cloudsync_refuses_or_is_down()
    {
        await SeedAsync(Row(1, "Málaga", "Spain"));
        daemon.CommandOutcome = CommandOutcome.Rejected;
        await SendAsync();
        daemon.Reachable = false;
        await SendAsync();
        (daemon.CommandOutcome, daemon.Reachable) = (null, true);
        daemon.Sent.Clear();

        await SendAsync();

        daemon.Sent.ShouldHaveSingleItem().ShouldBeOfType<TagFilesByPath>();
    }

    public void Dispose() => temporary.Dispose();

    private static string Tags(PathTags file) => string.Join(' ', file.Tags.Select(tag => $"{tag.Category}:{tag.Text}"));

    private static Photo Row(int number, string? town, string? country, string? localPath = "") => new()
    {
        ItemId = new Guid($"00000000-0000-0000-0000-{number:D12}"),
        AccountName = "Home",
        RelativePath = $"Pictures/{number}.jpg",
        LocalPath = localPath == string.Empty ? $"/photos/{number}.jpg" : localPath,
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

    private Task SendAsync() => new PlaceTagSender(temporary.Database, () => daemon, TimeSpan.FromMinutes(5), TimeProvider.System, NullLogger<PlaceTagSender>.Instance).RunAsync(Token);
}
