using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;
using static AStarDev.CloudSync.Daemon.TestsIntegration.ClassificationDaemonTestData;

namespace AStarDev.CloudSync.Daemon.TestsIntegration.Statistics;

public sealed class FileStatisticsQueriesShould
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task count_the_saved_files_by_type_and_category_and_not_as_new_when_first_seen_long_ago()
    {
        await using var host = await SeededHostAsync(Token);
        await SaveFilesAsync(host, Token, "Pictures/beach.jpg", "Pictures/sea.JPG", "Docs/c.txt");

        var view = await StatisticsAsync(host, new GetFileStatistics());

        (view.FileCount, view.TotalBytes, view.NewFiles.ThisMonth).ShouldBe((3L, 30L, 0L));
        view.Types.ShouldBe([new FileTypeView("jpg", 2, 20), new FileTypeView("txt", 1, 10)]);
        view.Categories.ShouldContain(category => category.Name == "Photo" && category.FileCount == 2);
        view.LargestFiles.Count.ShouldBe(3);
    }

    [Fact]
    public async Task count_only_images_when_asked()
    {
        await using var host = await SeededHostAsync(Token);
        await SaveFilesAsync(host, Token, "Pictures/beach.jpg", "Docs/c.txt");

        var view = await StatisticsAsync(host, new GetFileStatistics(ImagesOnly: true));

        view.FileCount.ShouldBe(1);
        view.Types.ShouldBe([new FileTypeView("jpg", 1, 10)]);
    }

    private static async Task<FileStatisticsView> StatisticsAsync(DaemonTestHost host, GetFileStatistics query)
        => (await host.Services.GetRequiredService<FileStatisticsQuery>().HandleAsync(query, Token)).ShouldBeOfType<Ok<FileStatisticsView, IpcError>>().Value;
}
