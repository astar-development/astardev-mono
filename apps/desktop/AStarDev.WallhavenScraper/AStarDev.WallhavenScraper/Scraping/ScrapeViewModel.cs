using System.Collections.ObjectModel;
using System.Windows.Input;
using AStarDev.FunctionalParadigm;
using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Database;
using AStarDev.WallhavenScraper.Localisation;
using AStarDev.WallhavenScraper.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace AStarDev.WallhavenScraper.Scraping;

/// <summary>
/// Run and Cancel for a scrape run (the selected modes: Hot, Top, then Categories), with a status line. <see cref="RunCommand"/> cannot start while a run is going, so only one run happens at a time.
/// A run reads the saved configuration with the modes ticked in the settings editor, saved or not, and saves those modes first; afterwards the settings
/// editor reloads, so it shows the new progress and the modes used, and a later save does not overwrite them.
/// The last <see cref="GalleryCapacity"/> wallpapers saved are shown in <see cref="Gallery"/>, newest first; a new run clears it, and it stays after the run ends.
/// </summary>
internal sealed partial class ScrapeViewModel : ObservableObject
{
    private readonly IScraperStore store;
    private readonly SearchOrchestrator scrape;
    private readonly SettingsViewModel settings;
    private readonly LocalisationService localisation;
    private readonly IThumbnailLoader thumbnails;
    private readonly ILogger<ScrapeViewModel> logger;
    private int run;
    private long saves;

    /// <summary>Creates the controls.</summary>
    public ScrapeViewModel(IScraperStore store, SearchOrchestrator scrape, SettingsViewModel settings, LocalisationService localisation, IThumbnailLoader thumbnails, RateLimitViewModel rateLimit, ILogger<ScrapeViewModel> logger)
    {
        this.store = store;
        this.scrape = scrape;
        this.settings = settings;
        this.localisation = localisation;
        this.thumbnails = thumbnails;
        this.logger = logger;
        RateLimit = rateLimit;
        RunCommand = new AsyncRelayCommand(RunAsync);
        CancelCommand = RunCommand.CreateCancelCommand();
    }

    /// <summary>Where the current or last run is.</summary>
    [ObservableProperty]
    public partial string Status { get; private set; } = string.Empty;

    /// <summary>The current or last run's wallpaper counts; a new run starts them at zero.</summary>
    [ObservableProperty]
    public partial ScrapeCounts Counts { get; private set; }

    /// <summary>How many tiles <see cref="Gallery"/> keeps.</summary>
    public const int GalleryCapacity = 50;

    /// <summary>The wallpapers saved this run, newest first, at most <see cref="GalleryCapacity"/>; the first is the latest. A dropped tile's image is disposed.</summary>
    public ObservableCollection<GalleryTile> Gallery { get; } = [];

    /// <summary>The rate-limit badge and retry countdown.</summary>
    public RateLimitViewModel RateLimit { get; }

    /// <summary>Runs the selected modes.</summary>
    public IAsyncRelayCommand RunCommand { get; }

    /// <summary>Stops the whole run; the category pages already complete keep their progress.</summary>
    public ICommand CancelCommand { get; }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        Status = localisation.Get(ScrapeText.Running);
        ClearGallery();
        Counts = default;
        settings.IsScrapeRunning = true;
        try
        {
            var loaded = (await store.LoadAsync(cancellationToken)).Map(WithTickedModes);
            var ready = await loaded.BindAsync(SaveModesAsync);
            if (ready is Fail<ScraperConfiguration, ScraperError> failure)
            {
                ScrapeLog.StartFailed(logger, failure.Error.Reason);
                Status = localisation.Format(ScrapeText.StartFailed, ("reason", failure.Error.Reason));
                return;
            }

            var summary = await scrape.RunAsync(((Ok<ScraperConfiguration, ScraperError>)ready).Value, Report, cancellationToken);
            ScrapeLog.Finished(logger, summary.Counts.Downloaded, summary.FailedCategories);
            Status = summary.FailedCategories == 0
                ? localisation.Format(ScrapeText.FinishedNoErrors, ("downloaded", summary.Counts.Downloaded))
                : localisation.Format(ScrapeText.Finished, ("downloaded", summary.Counts.Downloaded), ("failed", summary.FailedCategories));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            ScrapeLog.Cancelled(logger);
            Status = localisation.Get(ScrapeText.Cancelled);
        }
        finally
        {
            settings.IsScrapeRunning = false;
            await settings.LoadAsync(CancellationToken.None);
        }

        async Task<Result<ScraperConfiguration, ScraperError>> SaveModesAsync(ScraperConfiguration configuration)
            => (await store.SaveAsync(configuration, cancellationToken)).Map(_ => configuration);
    }

    private ScraperConfiguration WithTickedModes(ScraperConfiguration configuration)
        => configuration with { Settings = configuration.Settings with { RunHot = settings.RunHot, RunTop = settings.RunTop, RunCategories = settings.RunCategories } };

    private void Report(ScrapeProgress progress)
    {
        Status = localisation.Format(ScrapeText.Progress, ("category", progress.Category), ("page", progress.Page), ("pages", progress.LastPage), ("downloaded", progress.Counts.Downloaded));
        Counts = progress.Counts;
        if (progress.SavedFile is { } path) _ = LoadThumbnailAsync(path);
    }

    private async Task LoadThumbnailAsync(string path)
    {
        var (thisRun, order) = (run, saves++);
        // The decode is quick and its result is disposed if unwanted, so a cancelled run need not stop it.
        var image = await thumbnails.LoadAsync(path, CancellationToken.None);
        if (image is null) return;

        // A new run has cleared the gallery while this decoded.
        if (thisRun != run)
        {
            (image as IDisposable)?.Dispose();
            return;
        }

        var index = 0;
        while (index < Gallery.Count && Gallery[index].Order > order) index++;
        Gallery.Insert(index, new GalleryTile(image, Path.GetFileName(path), order));
        if (Gallery.Count > GalleryCapacity) RemoveTile(Gallery.Count - 1);
    }

    private void ClearGallery()
    {
        run++;
        while (Gallery.Count > 0) RemoveTile(Gallery.Count - 1);
    }

    private void RemoveTile(int index)
    {
        var image = Gallery[index].Image;
        Gallery.RemoveAt(index);
        (image as IDisposable)?.Dispose();
    }
}
