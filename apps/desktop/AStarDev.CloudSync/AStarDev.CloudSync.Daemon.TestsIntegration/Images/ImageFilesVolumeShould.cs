using System.Diagnostics;
using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.Daemon.TestsIntegration.Images;

[Collection(LargeLibraryCollection.Name)]
[Trait("Speed", "Slow")]
public sealed class ImageFilesVolumeShould
{
    private const int LargeTreeSize = 500_000;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task list_half_a_million_images_a_page_at_a_time()
    {
        var preparing = Stopwatch.StartNew();
        var library = await LargeLibraryDatabase.GetOrBuildAsync(LargeLibraryDatabase.Key(LargeTreeSize), Token);
        preparing.Stop();
        await using var host = DaemonTestHost.Create(seedDatabase: path =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.Copy(library, path);
        });
        await host.InitialiseDatabaseAsync(Token);

        var listing = Stopwatch.StartNew();
        var count = 0;
        var pages = 0;
        Guid? after = null;
        do
        {
            var page = await ImageFilesQueriesShould.PageAsync(host, new ListImageFiles(after));
            count += page.Files.Count;
            pages++;
            after = page.NextAfterItemId;
        }
        while (after is not null);

        listing.Stop();
        TestContext.Current.TestOutputHelper?.WriteLine($"Library of {LargeTreeSize} images ready in {preparing.Elapsed.TotalSeconds:F1} s; listed in {pages} pages in {listing.Elapsed.TotalSeconds:F1} s.");
        count.ShouldBe(LargeTreeSize);
    }
}
