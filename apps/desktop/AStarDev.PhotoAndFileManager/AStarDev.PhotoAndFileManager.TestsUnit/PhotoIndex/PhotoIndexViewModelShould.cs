using System.Globalization;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.Daemon;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;

public sealed class PhotoIndexViewModelShould
{
    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);

    [Theory]
    [InlineData("Starting", 0, null, null, "Photo index: starting…")]
    [InlineData("Syncing", 312_000, 498_000L, null, "Indexing photos: 312,000 of 498,000")]
    [InlineData("Syncing", 312_000, null, null, "Indexing photos: 312,000 so far")]
    [InlineData("UpToDate", 498_000, 498_000L, null, "Indexed 498,000 of 498,000 photos")]
    [InlineData("UpToDate", 498_000, null, null, "Indexed 498,000 photos")]
    [InlineData("Unavailable", 1_200, null, null, "Indexed 1,200 photos. CloudSync is not running; the index will be brought up to date when it is.")]
    [InlineData("Failed", 1_200, 5_000L, "The listing failed.", "The photo index could not be updated: The listing failed.")]
    public void word_the_progress_for_the_user(string state, long indexed, long? total, string? reason, string expected)
    {
        var view = ViewModel();

        view.Show(new PhotoIndexStatus(Enum.Parse<PhotoIndexState>(state), indexed, total, reason));

        view.StatusText.ShouldBe(expected);
    }

    [Fact]
    public void start_out_with_the_sync_status()
        => ViewModel().StatusText.ShouldBe("Photo index: starting…");

    private static PhotoIndexViewModel ViewModel()
    {
        var sync = new PhotoIndexSync(new PhotoDatabase("unused.db"), () => new FakeDaemon(), PhotoIndexSync.DefaultInterval, TimeProvider.System, NullLogger<PhotoIndexSync>.Instance);

        return new PhotoIndexViewModel(sync, English, CultureInfo.GetCultureInfo("en-GB"), action => action());
    }
}
