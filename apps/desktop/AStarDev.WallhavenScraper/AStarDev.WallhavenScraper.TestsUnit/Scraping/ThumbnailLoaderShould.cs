using AStarDev.WallhavenScraper.Scraping;

namespace AStarDev.WallhavenScraper.TestsUnit.Scraping;

public sealed class ThumbnailLoaderShould
{
    [Fact]
    public async Task GiveNothingForAFileThatIsMissingOrNotAnImage()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var folder = Directory.CreateTempSubdirectory("wallhaven-thumbnail-").FullName;
        var garbage = Path.Combine(folder, "garbage.jpg");
        await File.WriteAllTextAsync(garbage, "not an image", cancellationToken);

        (await new ThumbnailLoader().LoadAsync(Path.Combine(folder, "missing.jpg"), cancellationToken)).ShouldBeNull();
        (await new ThumbnailLoader().LoadAsync(garbage, cancellationToken)).ShouldBeNull();

        Directory.Delete(folder, true);
    }
}
