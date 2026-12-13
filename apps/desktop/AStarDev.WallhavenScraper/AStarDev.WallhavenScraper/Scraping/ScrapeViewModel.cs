using System.Windows.Input;
using AStarDev.FunctionalParadigm;
using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Database;
using AStarDev.WallhavenScraper.Localisation;
using AStarDev.WallhavenScraper.Settings;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace AStarDev.WallhavenScraper.Scraping;

/// <summary>
/// Run and Cancel for a scrape run (the selected modes: Hot, Top, then Categories), with a status line. <see cref="RunCommand"/> cannot start while a run is going, so only one run happens at a time.
/// A run reads the saved configuration with the modes ticked in the settings editor, saved or not, and saves those modes first; afterwards the settings
/// editor reloads, so it shows the new progress and the modes used, and a later save does not overwrite them.
/// Each wallpaper saved is shown as <see cref="Thumbnail"/>; a new run clears it, and it stays after the run ends.
/// </summary>
internal sealed partial class ScrapeViewModel : ObservableObject
{
    private readonly IScraperStore store;
    private readonly SearchOrchestrator scrape;
    private readonly SettingsViewModel settings;
    private readonly LocalisationService localisation;
    private readonly IThumbnailLoader thumbnails;
    private readonly ILogger<ScrapeViewModel> logger;
    private string? latestSaved;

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

    /// <summary>A small image of the wallpaper saved last this run; <see langword="null"/> before the run's first download.</summary>
    [ObservableProperty]
    public partial IImage? Thumbnail { get; private set; }

    /// <summary>The file name of the wallpaper in <see cref="Thumbnail"/>, for its tooltip and accessible name.</summary>
    [ObservableProperty]
    public partial string? ThumbnailName { get; private set; }

    /// <summary>The rate-limit badge and retry countdown.</summary>
    public RateLimitViewModel RateLimit { get; }

    /// <summary>Runs the selected modes.</summary>
    public IAsyncRelayCommand RunCommand { get; }

    /// <summary>Stops the whole run; the category pages already complete keep their progress.</summary>
    public ICommand CancelCommand { get; }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        Status = localisation.Get(ScrapeText.Running);
        ShowThumbnail(null, null);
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
        latestSaved = path;
        // The decode is quick and its result is disposed if unwanted, so a cancelled run need not stop it.
        var image = await thumbnails.LoadAsync(path, CancellationToken.None);
        if (image is null) return;

        // A later download, or a new run, has superseded this one while it decoded.
        if (latestSaved != path)
        {
            (image as IDisposable)?.Dispose();
            return;
        }

        ShowThumbnail(image, Path.GetFileName(path));
    }

    private void ShowThumbnail(IImage? image, string? name)
    {
        var previous = Thumbnail;
        Thumbnail = image;
        ThumbnailName = name;
        if (image is null) latestSaved = null;
        (previous as IDisposable)?.Dispose();
    }
}
