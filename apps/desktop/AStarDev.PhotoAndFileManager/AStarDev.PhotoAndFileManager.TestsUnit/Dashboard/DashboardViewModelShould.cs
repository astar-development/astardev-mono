using AStarDev.CloudSync.IPC;
using AStarDev.PhotoAndFileManager.Dashboard;
using AStarDev.PhotoAndFileManager.Localisation;
using Microsoft.Extensions.Time.Testing;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Dashboard;

public sealed class DashboardViewModelShould
{
    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);
    private static readonly Guid Ada = Guid.NewGuid();
    private static readonly Guid Bob = Guid.NewGuid();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void start_out_loading()
    {
        var dashboard = Dashboard(new FakeStatistics());

        dashboard.State.ShouldBe(DashboardState.Loading);
        dashboard.MessageText.ShouldBe(English.Get(PhotoManagerText.Loading));
    }

    [Fact]
    public async Task show_the_new_file_counts_and_totals()
    {
        var source = Source(new FileStatisticsView(12_345, 1_500_000_000, new NewFilesView(3, 40, 1_200), [], [], [], [], 0));
        var dashboard = Dashboard(source);

        await dashboard.RefreshAsync(Token);

        dashboard.State.ShouldBe(DashboardState.Ready);
        (dashboard.NewToday, dashboard.NewThisWeek, dashboard.NewThisMonth, dashboard.FileCount, dashboard.TotalSize).ShouldBe(("3", "40", "1,200", "12,345", "1.5 GB"));
    }

    [Fact]
    public async Task label_the_size_bands_largest_first()
    {
        var source = Source(Empty() with { SizeBands = [new SizeBandView(1_000_000_000, null, 1, 2_000_000_000), new SizeBandView(1_000_000, 1_000_000_000, 2, 30_000_000), new SizeBandView(0, 1_000_000, 3, 1_500)] });
        var dashboard = Dashboard(source);

        await dashboard.RefreshAsync(Token);

        dashboard.SizeBands.Select(band => (band.Label, band.Files, band.Size)).ShouldBe([("1.0 GB and over", "1", "2.0 GB"), ("1.0 MB to 1.0 GB", "2", "30 MB"), ("Under 1.0 MB", "3", "1.5 KB")]);
    }

    [Fact]
    public async Task list_the_largest_files_with_their_name_folder_and_account()
    {
        var source = Source(Empty() with { LargestFiles = [new LargestFileView(Guid.NewGuid(), "Pictures/2024/big.mp4", 3_000_000_000, "ada@example.com")] });
        var dashboard = Dashboard(source);

        await dashboard.RefreshAsync(Token);

        var file = dashboard.LargestFiles.ShouldHaveSingleItem();
        (file.Name, file.Folder, file.Account, file.Size).ShouldBe(("big.mp4", "Pictures/2024", "ada@example.com", "3.0 GB"));
    }

    [Fact]
    public async Task name_files_without_an_extension_and_add_the_uncategorised_to_the_categories()
    {
        var source = Source(Empty() with { Types = [new FileTypeView("jpg", 5, 50), new FileTypeView("", 1, 1)], Categories = [new CategoryCountView("Photo", 5)], UncategorisedCount = 2 });
        var dashboard = Dashboard(source);

        await dashboard.RefreshAsync(Token);

        dashboard.Types.Select(type => (type.Name, type.Files)).ShouldBe([("jpg", "5"), (English.Get(PhotoManagerText.NoExtension), "1")]);
        dashboard.Categories.Select(category => (category.Name, category.Files)).ShouldBe([("Photo", "5"), (English.Get(PhotoManagerText.Uncategorised), "2")]);
    }

    [Fact]
    public async Task offer_every_account_after_all_accounts_and_keep_the_choice_across_refreshes()
    {
        var source = Source(Empty());
        source.Accounts.AddRange([new AccountOption(Ada, "ada@example.com"), new AccountOption(Bob, "bob@example.com")]);
        var dashboard = Dashboard(source);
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
        var source = Source(Empty());
        source.Accounts.Add(new AccountOption(Ada, "ada@example.com"));
        var dashboard = Dashboard(source);
        await dashboard.RefreshAsync(Token);

        dashboard.SelectedAccount = dashboard.Accounts[1];
        dashboard.ImagesOnly = true;
        await dashboard.RefreshAsync(Token);

        source.Asked[0].ShouldBe(((Guid?)null, false, 20));
        source.Asked[^1].ShouldBe((Ada, true, 20));
    }

    [Fact]
    public async Task refresh_when_a_filter_changes()
    {
        var source = Source(Empty());
        var dashboard = Dashboard(source);
        await dashboard.RefreshAsync(Token);

        dashboard.ImagesOnly = true;
        await WaitForAsync(() => source.Asked.Count == 2);

        source.Asked[^1].PhotosOnly.ShouldBeTrue();
    }

    [Fact]
    public async Task say_why_the_statistics_could_not_be_read_and_keep_the_last_figures()
    {
        var source = Source(new FileStatisticsView(7, 7, new NewFilesView(1, 1, 1), [], [], [], [], 0));
        var dashboard = Dashboard(source);
        await dashboard.RefreshAsync(Token);

        source.Failure = "The file statistics could not be read.";
        await dashboard.RefreshAsync(Token);

        (dashboard.State, dashboard.MessageText, dashboard.FileCount).ShouldBe((DashboardState.Unavailable, "The file statistics could not be read.", "7"));
    }

    [Fact]
    public async Task refresh_again_every_interval_until_cancelled()
    {
        var source = Source(Empty());
        var time = new FakeTimeProvider();
        var dashboard = Dashboard(source, time);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var running = dashboard.RunAsync(stop.Token);
        await WaitForAsync(() => source.Asked.Count == 1);
        time.Advance(DashboardViewModel.Interval);
        await WaitForAsync(() => source.Asked.Count == 2);
        await stop.CancelAsync();

        await running;
    }

    private static FakeStatistics Source(FileStatisticsView statistics) => new() { Statistics = statistics };

    private static FileStatisticsView Empty() => new(0, 0, new NewFilesView(0, 0, 0), [], [], [], [], 0);

    private static DashboardViewModel Dashboard(FakeStatistics source, TimeProvider? time = null)
        => new(source, English, System.Globalization.CultureInfo.GetCultureInfo("en-GB"), time ?? TimeProvider.System, action => action());

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 200 && !condition(); attempt++) await Task.Delay(10, Token);

        condition().ShouldBeTrue();
    }
}
