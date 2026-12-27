using System.Globalization;
using AStarDev.CloudSync.IPC;
using AStarDev.PhotoAndFileManager.Application;
using AStarDev.PhotoAndFileManager.Cleanup;
using AStarDev.PhotoAndFileManager.Duplicates;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Storage;
using AStarDev.PhotoAndFileManager.TestsUnit.Daemon;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Storage;

public sealed class StorageReportViewModelShould : IDisposable
{
    private const long Mb = 1024 * 1024;

    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);
    private static readonly Guid Ada = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid Bob = Guid.Parse("00000000-0000-0000-0000-00000000000b");

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly FakeDaemon daemon = new();
    private readonly Picker picker = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task show_each_account_s_storage_beside_what_it_could_save_and_a_total()
    {
        await SeedLibraryAsync();
        daemon.Insights.Add(new ProviderInsightsView(Ada, null, 1000 * Mb, 5000 * Mb, 0, 0));
        daemon.Insights.Add(new ProviderInsightsView(Bob, null, 400 * Mb, 1000 * Mb, 0, 0));

        var report = await ReportAsync();

        report.Rows.Select(row => (row.Name, row.UsedText, row.TotalText, row.ReclaimableText, row.ShareText, row.ElsewhereText)).ShouldBe([
            ("Ada", "1,000.0 MB", "4.9 GB", "150.0 MB", "15.0%", string.Empty),
            ("Bob", "400.0 MB", "1,000.0 MB", "0 KB", "0.0%", "300.0 MB also stored in another account"),
            ("All accounts", "1.4 GB", "5.9 GB", "150.0 MB", "10.7%", "300.0 MB also stored in another account")
        ]);
        report.Rows[0].Segments.Select(segment => (segment.Reason, segment.Width)).ShouldBe([
            (SavingReason.ExactDuplicates, StorageReportViewModel.BarWidth * 100 / 150), (SavingReason.Screenshots, StorageReportViewModel.BarWidth * 50 / 150)
        ]);
        report.MessageText.ShouldBeEmpty();
    }

    [Fact]
    public async Task show_the_storage_as_unknown_when_the_provider_cannot_say()
    {
        await SeedLibraryAsync();
        daemon.ProvidersFailure = "offline";

        var report = await ReportAsync();

        report.Rows.Select(row => (row.Name, row.UsedText, row.TotalText, row.ShareText)).ShouldBe([
            ("Ada", "unknown", "unknown", string.Empty), ("Bob", "unknown", "unknown", string.Empty), ("All accounts", "unknown", "unknown", string.Empty)
        ]);
        report.Rows[0].ReclaimableText.ShouldBe("150.0 MB");
    }

    [Theory]
    [InlineData((int)SavingReason.ExactDuplicates, MainWindowViewModel.ReviewDuplicatesTab, (int)DuplicateKind.Exact, null)]
    [InlineData((int)SavingReason.SimilarShots, MainWindowViewModel.ReviewDuplicatesTab, (int)DuplicateKind.Similar, null)]
    [InlineData((int)SavingReason.Bursts, MainWindowViewModel.ReviewDuplicatesTab, (int)DuplicateKind.Burst, null)]
    [InlineData((int)SavingReason.Screenshots, MainWindowViewModel.ReviewCleanupTab, null, (int)CleanupKind.Screenshots)]
    [InlineData((int)SavingReason.Blurry, MainWindowViewModel.ReviewCleanupTab, null, (int)CleanupKind.Blurry)]
    [InlineData((int)SavingReason.LargeVideos, MainWindowViewModel.ReviewCleanupTab, null, (int)CleanupKind.LargeVideos)]
    public void link_each_reason_to_its_review_screen(int reason, int tab, int? duplicates, int? cleanup)
        => MainWindowViewModel.ReviewFor((SavingReason)reason).ShouldBe((tab, (DuplicateKind?)duplicates, (CleanupKind?)cleanup));

    [Fact]
    public async Task export_the_report_as_csv_in_bytes_leaving_unknown_storage_empty()
    {
        await SeedLibraryAsync();
        daemon.Insights.Add(new ProviderInsightsView(Ada, null, 1000 * Mb, 5000 * Mb, 0, 0));
        var report = await ReportAsync();
        picker.Chosen = Path.Combine(Path.GetDirectoryName(temporary.Database.Path)!, "report.csv");

        await report.ExportCommand.ExecuteAsync(null);

        (await File.ReadAllLinesAsync(picker.Chosen, Token)).ShouldBe([
            "Account,UsedBytes,TotalBytes,ReclaimableBytes,ExactDuplicatesBytes,SimilarShotsBytes,BurstsBytes,ScreenshotsBytes,BlurryBytes,LargeVideosBytes,AlsoInAnotherAccountBytes",
            $"Ada,{1000 * Mb},{5000 * Mb},{150 * Mb},{100 * Mb},0,0,{50 * Mb},0,0,0",
            $"Bob,,,0,0,0,0,0,0,0,{300 * Mb}",
            $"All accounts,,,{150 * Mb},{100 * Mb},0,0,{50 * Mb},0,0,{300 * Mb}"
        ]);
        report.MessageText.ShouldBe($"Saved the storage report to {picker.Chosen}");
    }

    public void Dispose() => temporary.Dispose();

    private async Task<StorageReportViewModel> ReportAsync()
    {
        daemon.Accounts.Add(new AccountView(Ada, "Ada", "OneDrive", AccountState.Connected));
        daemon.Accounts.Add(new AccountView(Bob, "Bob", "OneDrive", AccountState.Connected));
        var savings = new StorageSavings(new DuplicateReview(temporary.Database, new ExactDuplicates(temporary.Database), new SimilarPhotos(temporary.Database)), new CleanupReview(temporary.Database));
        var report = new StorageReportViewModel(() => daemon, savings, picker, English, CultureInfo.GetCultureInfo("en-GB"));
        await report.RefreshCommand.ExecuteAsync(null);

        return report;
    }

    // Ada: an exact copy of 100 MB and a 50 MB screenshot; Bob: a 300 MB copy of a photo kept in Ada's account.
    private async Task SeedLibraryAsync()
    {
        await SeedAsync("/home/ada/Downloads/a.jpg", 100 * Mb, "a", Ada, "Ada");
        await SeedAsync("/home/ada/Pictures/a.jpg", 100 * Mb, "a", Ada, "Ada");
        await SeedAsync("/home/ada/Pictures/shot.png", 50 * Mb, "shot", Ada, "Ada", screenshot: true);
        await SeedAsync("/home/ada/Pictures/b.jpg", 300 * Mb, "b", Ada, "Ada");
        await SeedAsync("/home/bob/Downloads/b.jpg", 300 * Mb, "b", Bob, "Bob");
    }

    private async Task SeedAsync(string localPath, long size, string hash, Guid account, string accountName, bool screenshot = false)
    {
        var database = await temporary.MigratedAsync();
        await using var context = database.CreateContext();
        _ = context.Photos.Add(new Photo
        {
            ItemId = Guid.NewGuid(), AccountId = account, AccountName = accountName, RelativePath = Path.GetFileName(localPath), LocalPath = localPath, Size = size,
            LocalHash = hash, ScreenshotRule = screenshot ? ScreenshotRule.Name : null
        });
        _ = await context.SaveChangesAsync(Token);
    }

    private sealed class Picker : ISaveFilePicker
    {
        public string? Chosen { get; set; }

        public Task<string?> PickSaveFileAsync(string title, string suggestedName, CancellationToken cancellationToken) => Task.FromResult(Chosen);
    }
}
