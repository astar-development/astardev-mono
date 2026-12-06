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
/// </summary>
internal sealed partial class ScrapeViewModel : ObservableObject
{
    private readonly IScraperStore store;
    private readonly SearchOrchestrator scrape;
    private readonly SettingsViewModel settings;
    private readonly LocalisationService localisation;
    private readonly ILogger<ScrapeViewModel> logger;

    /// <summary>Creates the controls.</summary>
    public ScrapeViewModel(IScraperStore store, SearchOrchestrator scrape, SettingsViewModel settings, LocalisationService localisation, ILogger<ScrapeViewModel> logger)
    {
        this.store = store;
        this.scrape = scrape;
        this.settings = settings;
        this.localisation = localisation;
        this.logger = logger;
        RunCommand = new AsyncRelayCommand(RunAsync);
        CancelCommand = RunCommand.CreateCancelCommand();
    }

    /// <summary>Where the current or last run is.</summary>
    [ObservableProperty]
    public partial string Status { get; private set; } = string.Empty;

    /// <summary>Runs the selected modes.</summary>
    public IAsyncRelayCommand RunCommand { get; }

    /// <summary>Stops the whole run; the category pages already complete keep their progress.</summary>
    public ICommand CancelCommand { get; }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        Status = localisation.Get(ScrapeText.Running);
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
            ScrapeLog.Finished(logger, summary.Downloaded, summary.FailedCategories);
            Status = localisation.Format(ScrapeText.Finished, ("downloaded", summary.Downloaded), ("failed", summary.FailedCategories));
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
        => Status = localisation.Format(ScrapeText.Progress, ("category", progress.Category), ("page", progress.Page), ("pages", progress.LastPage), ("downloaded", progress.Downloaded));
}
