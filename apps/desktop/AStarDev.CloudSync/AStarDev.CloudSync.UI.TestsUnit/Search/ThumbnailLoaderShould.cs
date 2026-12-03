using AStarDev.CloudSync.UI.Search;

namespace AStarDev.CloudSync.UI.TestsUnit.Search;

public sealed class ThumbnailLoaderShould
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task give_nothing_for_a_file_that_is_missing_empty_or_not_an_image()
    {
        var loader = new ThumbnailLoader();
        var folder = Directory.CreateTempSubdirectory("cloudsync-thumbnail-").FullName;
        var empty = Path.Combine(folder, "empty.png");
        var garbage = Path.Combine(folder, "garbage.png");
        await File.WriteAllBytesAsync(empty, [], Token);
        await File.WriteAllTextAsync(garbage, "not an image", Token);

        (await loader.LoadAsync(Path.Combine(folder, "missing.png"), Token)).ShouldBeNull();
        (await loader.LoadAsync(empty, Token)).ShouldBeNull();
        (await loader.LoadAsync(garbage, Token)).ShouldBeNull();

        Directory.Delete(folder, true);
    }
}
