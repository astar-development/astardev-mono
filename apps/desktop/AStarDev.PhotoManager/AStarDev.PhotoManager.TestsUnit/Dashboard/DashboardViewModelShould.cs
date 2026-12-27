using AStarDev.CloudSync.IPC;
using AStarDev.PhotoManager.Daemon;
using AStarDev.PhotoManager.Dashboard;
using AStarDev.PhotoManager.Localisation;
using AStarDev.PhotoManager.TestsUnit.Daemon;
using Microsoft.Extensions.Time.Testing;

namespace AStarDev.PhotoManager.TestsUnit.Dashboard;

public sealed class DashboardViewModelShould
{
    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);
    private static readonly Guid Ada = Guid.NewGuid();
    private static readonly Guid Bob = Guid.NewGuid();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void start_out_loading()
    {
        var dashboard = Dashboard(new FakeDaemon());

        dashboard.State.ShouldBe(DashboardState.Loading);
        dashboard.MessageText.ShouldBe(English.Get(PhotoManagerText.Loading));
    }

    [Fact]
    public async Task show_the_new_file_counts_and_totals()
    {
        var daemon = Daemon(new FileStatisticsView(12_345, 1_500_000_000, new NewFilesView(3, 40, 1_200), [], [], [], [], 0));
        var dashboard = Dashboard(daemon);

        await dashboard.RefreshAsync(Token);

        dashboard.State.ShouldBe(DashboardState.Ready);
        (dashboard.NewToday, dashboard.NewThisWeek, dashboard.NewThisMonth, dashboard.FileCount, dashboard.TotalSize).ShouldBe(("3", "40", "1,200", "12,345", "1.5 GB"));
    }

    [Fact]
    public async Task label_the_size_bands_largest_first()
    {
        var daemon = Daemon(Empty() with { SizeBands = [new SizeBandView(1_000_000_000, null, 1, 2_000_000_000), new SizeBandView(1_000_000, 1_000_000_000, 2, 30_000_000), new SizeBandView(0, 1_000_000, 3, 1_500)] });
        var dashboard = Dashboard(daemon);

        await dashboard.RefreshAsync(Token);

        dashboard.SizeBands.Select(band => (band.Label, band.Files, band.Size)).ShouldBe([("1.0 GB and over", "1", "2.0 GB"), ("1.0 MB to 1.0 GB", "2", "30 MB"), ("Under 1.0 MB", "3", "1.5 KB")]);
    }

    [Fact]
    public async Task list_the_largest_files_with_their_name_folder_and_account()
    {
        var daemon = Daemon(Empty() with { LargestFiles = [new LargestFileView(Guid.NewGuid(), "Pictures/2024/big.mp4", 3_000_000_000, "ada@example.com")] });
        var dashboard = Dashboard(daemon);

        await dashboard.RefreshAsync(Token);

        var file = dashboard.LargestFiles.ShouldHaveSingleItem();
        (file.Name, file.Folder, file.Account, file.Size).ShouldBe(("big.mp4", "Pictures/2024", "ada@example.com", "3.0 GB"));
    }

    [Fact]
    public async Task name_files_without_an_extension_and_add_the_uncategorised_to_the_categories()
    {
        var daemon = Daemon(Empty() with { Types = [new FileTypeView("jpg", 5, 50), new FileTypeView("", 1, 1)], Categories = [new CategoryCountView("Photo", 5)], UncategorisedCount = 2 });
        var dashboard = Dashboard(daemon);

        await dashboard.RefreshAsync(Token);

        dashboard.Types.Select(type => (type.Name, type.Files)).ShouldBe([("jpg", "5"), (English.Get(PhotoManagerText.NoExtension), "1")]);
        dashboard.Categories.Select(category => (category.Name, category.Files)).ShouldBe([("Photo", "5"), (English.Get(PhotoManagerText.Uncategorised), "2")]);
    }

    [Fact]
    public async Task offer_every_account_after_all_accounts_and_keep_the_choice_across_refreshes()
    {
        var daemon = Daemon(Empty());
        daemon.Accounts.AddRange([new AccountView(Ada, "ada@example.com", "OneDrive", AccountState.Connected), new AccountView(Bob, "bob@example.com", "OneDrive", AccountState.Connected)]);
        var dashboard = Dashboard(daemon);
        await dashboard.RefreshAsync(Token);

        dashboard.Accounts.Select(account => account.Name).ShouldBe([English.Get(PhotoManagerText.AllAccounts), "ada@example.com", "bob@example.com"]);
        dashboard.SelectedAccount.ShouldBe(dashboard.Accounts[0]);

        dashboard.SelectedAccount = dashboard.Accounts[2];
        await dashboard.RefreshAsync(Token);

        dashboard.SelectedAccount.ShouldNotBeNull().Id.ShouldBe(Bob);
    }

    [Fact]
    public async Task ask_for_the_chosen_account_and_images_only()
    {
        var daemon = Daemon(Empty());
        daemon.Accounts.Add(new AccountView(Ada, "ada@example.com", "OneDrive", AccountState.Connected));
        var dashboard = Dashboard(daemon);
        await dashboard.RefreshAsync(Token);

        dashboard.SelectedAccount = dashboard.Accounts[1];
        dashboard.ImagesOnly = true;
        await dashboard.RefreshAsync(Token);

        daemon.StatisticsAsked[0].ShouldBe(new GetFileStatistics(null, false, 20));
        daemon.StatisticsAsked[^1].ShouldBe(new GetFileStatistics(Ada, true, 20));
    }

    [Fact]
    public async Task refresh_when_a_filter_changes()
    {
        var daemon = Daemon(Empty());
        var dashboard = Dashboard(daemon);
        await dashboard.RefreshAsync(Token);

        dashboard.ImagesOnly = true;
        await WaitForAsync(() => daemon.StatisticsAsked.Count == 2);

        daemon.StatisticsAsked[^1].ImagesOnly.ShouldBeTrue();
    }

    [Fact]
    public async Task say_the_daemon_is_not_running_and_keep_the_last_figures()
    {
        var daemon = Daemon(new FileStatisticsView(7, 7, new NewFilesView(1, 1, 1), [], [], [], [], 0));
        var dashboard = Dashboard(daemon);
        await dashboard.RefreshAsync(Token);

        daemon.Reachable = false;
        await dashboard.RefreshAsync(Token);

        dashboard.State.ShouldBe(DashboardState.Unavailable);
        dashboard.MessageText.ShouldBe(English.Get(PhotoManagerText.Unavailable));
        dashboard.FileCount.ShouldBe("7");
    }

    [Fact]
    public async Task show_why_the_statistics_could_not_be_read()
    {
        var daemon = Daemon(Empty());
        daemon.StatisticsFailure = "The file statistics could not be read.";
        var dashboard = Dashboard(daemon);

        await dashboard.RefreshAsync(Token);

        dashboard.State.ShouldBe(DashboardState.Unavailable);
        dashboard.MessageText.ShouldBe(English.Format(PhotoManagerText.StatisticsFailed, ("reason", "The file statistics could not be read.")));
    }

    [Fact]
    public async Task close_the_connection_after_each_refresh()
    {
        var daemon = Daemon(Empty());

        await Dashboard(daemon).RefreshAsync(Token);

        daemon.Disposals.ShouldBe(1);
    }

    [Fact]
    public async Task refresh_again_every_interval_until_cancelled()
    {
        var daemon = Daemon(Empty());
        var time = new FakeTimeProvider();
        var dashboard = Dashboard(daemon, time);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var running = dashboard.RunAsync(stop.Token);
        await WaitForAsync(() => daemon.StatisticsAsked.Count == 1);
        time.Advance(DashboardViewModel.Interval);
        await WaitForAsync(() => daemon.StatisticsAsked.Count == 2);
        await stop.CancelAsync();

        await running;
    }

    [Fact]
    public async Task try_again_soon_while_cloudsync_is_not_running()
    {
        var daemon = Daemon(Empty());
        daemon.Reachable = false;
        var time = new FakeTimeProvider();
        var dashboard = Dashboard(daemon, time);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var running = dashboard.RunAsync(stop.Token);
        await WaitForAsync(() => dashboard.State == DashboardState.Unavailable);
        daemon.Reachable = true;
        time.Advance(DaemonConnection.RetryInterval);
        await WaitForAsync(() => dashboard.State == DashboardState.Ready);
        time.Advance(DaemonConnection.RetryInterval);
        await Task.Delay(50, Token);
        await stop.CancelAsync();
        await running;

        daemon.StatisticsAsked.Count.ShouldBe(1);
    }

    private static FakeDaemon Daemon(FileStatisticsView statistics) => new() { Statistics = statistics };

    private static FileStatisticsView Empty() => new(0, 0, new NewFilesView(0, 0, 0), [], [], [], [], 0);

    private static DashboardViewModel Dashboard(FakeDaemon daemon, TimeProvider? time = null)
        => new(new CloudSyncFileStatistics(() => daemon, English), English, System.Globalization.CultureInfo.GetCultureInfo("en-GB"), time ?? TimeProvider.System, action => action());

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 200 && !condition(); attempt++) await Task.Delay(10, Token);

        condition().ShouldBeTrue();
    }
}
