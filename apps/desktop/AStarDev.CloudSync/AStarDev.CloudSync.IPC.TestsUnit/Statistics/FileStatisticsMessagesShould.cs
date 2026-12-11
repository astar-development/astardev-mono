using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.IPC.TestsUnit.Statistics;

public sealed class FileStatisticsMessagesShould
{
    [Fact]
    public void carry_the_statistics_request_across_the_wire()
    {
        var account = Guid.NewGuid();

        var read = IpcJson.FromElement<GetFileStatistics>(IpcJson.ToElement(new GetFileStatistics(account, true, 5)).ShouldSucceed()).ShouldSucceed();

        read.ShouldBe(new GetFileStatistics(account, true, 5));
    }

    [Fact]
    public void ask_for_every_account_and_file_type_and_twenty_largest_files_by_default()
        => new GetFileStatistics().ShouldBe(new GetFileStatistics(null, false, 20));

    [Fact]
    public void carry_every_statistic_across_the_wire()
    {
        var item = Guid.NewGuid();
        var view = new FileStatisticsView(3, 300, new NewFilesView(1, 2, 3), [new SizeBandView(100, null, 1, 200), new SizeBandView(0, 100, 2, 100)],
            [new LargestFileView(item, "Pictures/big.jpg", 200, "ada@example.com")], [new FileTypeView("jpg", 3, 300)], [new CategoryCountView("Photo", 2)], 1);

        var read = IpcJson.FromElement<FileStatisticsView>(IpcJson.ToElement(view).ShouldSucceed()).ShouldSucceed();

        (read.FileCount, read.TotalBytes, read.NewFiles, read.UncategorisedCount).ShouldBe((3L, 300L, new NewFilesView(1, 2, 3), 1L));
        read.SizeBands.ShouldBe(view.SizeBands);
        read.LargestFiles.ShouldBe(view.LargestFiles);
        read.Types.ShouldBe(view.Types);
        read.Categories.ShouldBe(view.Categories);
    }
}
