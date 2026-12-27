using System.Globalization;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Places;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;

public sealed class PhotoWorkerViewModelShould
{
    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);

    private readonly PhotoMetadataWorker worker = new(new PhotoDatabase("unused.db"), 1, TimeProvider.System, new Gazetteer(), NullLogger<PhotoMetadataWorker>.Instance);

    [Theory]
    [InlineData("Starting", 0, false, null, "Photo details: starting…")]
    [InlineData("Working", 12_500, false, null, "Reading photo details: 12,500 left")]
    [InlineData("Working", 12_500, true, null, "Reading photo details is paused: 12,500 left")]
    [InlineData("Idle", 0, false, null, "Photo details are up to date")]
    [InlineData("Idle", 0, true, null, "Reading photo details is paused: 0 left")]
    [InlineData("Failed", 3, false, "The database is locked.", "Photo details could not be read: The database is locked.")]
    public void word_the_metadata_progress_for_the_user(string state, long pending, bool paused, string? reason, string expected)
    {
        var view = ViewModel(PhotoWorkerTexts.Metadata);

        view.Show(new PhotoWorkerStatus(Enum.Parse<PhotoWorkerState>(state), pending, paused, reason));

        view.StatusText.ShouldBe(expected);
    }

    [Theory]
    [InlineData("Starting", 0, false, null, "Similarity fingerprints: starting…")]
    [InlineData("Working", 12_500, false, null, "Fingerprinting photos for similarity: 12,500 left")]
    [InlineData("Working", 12_500, true, null, "Fingerprinting photos is paused: 12,500 left")]
    [InlineData("Preparing", 12_500, false, null, "Downloading AI models…")]
    [InlineData("Idle", 0, false, null, "Similarity fingerprints are up to date")]
    [InlineData("Failed", 3, false, "The database is locked.", "Similarity fingerprints could not be made: The database is locked.")]
    public void word_the_hashing_progress_for_the_user(string state, long pending, bool paused, string? reason, string expected)
    {
        var view = ViewModel(PhotoWorkerTexts.PerceptualHashes);

        view.Show(new PhotoWorkerStatus(Enum.Parse<PhotoWorkerState>(state), pending, paused, reason));

        view.StatusText.ShouldBe(expected);
    }

    [Fact]
    public void start_out_with_the_worker_status_and_offer_to_pause()
    {
        var view = ViewModel(PhotoWorkerTexts.Metadata);

        (view.StatusText, view.ToggleText).ShouldBe(("Photo details: starting…", "Pause"));
    }

    [Fact]
    public void pause_the_worker_and_offer_to_resume_then_resume_it()
    {
        var view = ViewModel(PhotoWorkerTexts.Metadata);

        view.TogglePauseCommand.Execute(null);

        (worker.IsPaused, view.ToggleText, view.StatusText).ShouldBe((true, "Resume", "Reading photo details is paused: 0 left"));

        view.TogglePauseCommand.Execute(null);

        (worker.IsPaused, view.ToggleText).ShouldBe((false, "Pause"));
    }

    [Fact]
    public void summarise_active_paused_failed_and_up_to_date_workers()
    {
        var metadata = ViewModel(PhotoWorkerTexts.Metadata);
        var hashes = ViewModel(PhotoWorkerTexts.PerceptualHashes);
        var summary = new PhotoWorkerSummaryViewModel([metadata, hashes], English);

        summary.StatusText.ShouldBe("Background workers active: 2");
        metadata.Show(new PhotoWorkerStatus(PhotoWorkerState.Failed, 3, Reason: "Database locked"));
        hashes.Show(new PhotoWorkerStatus(PhotoWorkerState.Working, 12, Paused: true));
        summary.StatusText.ShouldBe("Background workers: 1 paused, 1 failed");

        metadata.Show(new PhotoWorkerStatus(PhotoWorkerState.Idle, 0));
        hashes.Show(new PhotoWorkerStatus(PhotoWorkerState.Idle, 0));
        summary.StatusText.ShouldBe("Background processing is up to date");
    }

    private PhotoWorkerViewModel ViewModel(PhotoWorkerTexts texts) => new(worker, texts, English, CultureInfo.GetCultureInfo("en-GB"), action => action());
}
