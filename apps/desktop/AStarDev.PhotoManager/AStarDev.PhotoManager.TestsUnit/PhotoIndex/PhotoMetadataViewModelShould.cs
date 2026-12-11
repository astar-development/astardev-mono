using System.Globalization;
using AStarDev.PhotoManager.Localisation;
using AStarDev.PhotoManager.PhotoIndex;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.PhotoManager.TestsUnit.PhotoIndex;

public sealed class PhotoMetadataViewModelShould
{
    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);

    private readonly PhotoMetadataWorker worker = new(new PhotoDatabase("unused.db"), 1, TimeProvider.System, NullLogger<PhotoMetadataWorker>.Instance);

    [Theory]
    [InlineData("Starting", 0, false, null, "Photo details: starting…")]
    [InlineData("Reading", 12_500, false, null, "Reading photo details: 12,500 left")]
    [InlineData("Reading", 12_500, true, null, "Reading photo details is paused: 12,500 left")]
    [InlineData("Idle", 0, false, null, "Photo details are up to date")]
    [InlineData("Idle", 0, true, null, "Reading photo details is paused: 0 left")]
    [InlineData("Failed", 3, false, "The database is locked.", "Photo details could not be read: The database is locked.")]
    public void word_the_progress_for_the_user(string state, long pending, bool paused, string? reason, string expected)
    {
        var view = ViewModel();

        view.Show(new PhotoMetadataStatus(Enum.Parse<PhotoMetadataState>(state), pending, paused, reason));

        view.StatusText.ShouldBe(expected);
    }

    [Fact]
    public void start_out_with_the_worker_status_and_offer_to_pause()
    {
        var view = ViewModel();

        (view.StatusText, view.ToggleText).ShouldBe(("Photo details: starting…", "Pause"));
    }

    [Fact]
    public void pause_the_worker_and_offer_to_resume_then_resume_it()
    {
        var view = ViewModel();

        view.TogglePauseCommand.Execute(null);

        (worker.IsPaused, view.ToggleText, view.StatusText).ShouldBe((true, "Resume", "Reading photo details is paused: 0 left"));

        view.TogglePauseCommand.Execute(null);

        (worker.IsPaused, view.ToggleText).ShouldBe((false, "Pause"));
    }

    private PhotoMetadataViewModel ViewModel() => new(worker, English, CultureInfo.GetCultureInfo("en-GB"), action => action());
}
