using System.Collections.ObjectModel;
using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Database;
using AStarDev.WallhavenScraper.Localisation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace AStarDev.WallhavenScraper.Settings;

/// <summary>
/// The settings editor: the Wallhaven paths, API key, folders, search categories and person categories. Loads from and saves to the
/// scraper's database, imports the old scraper's JSON and exports without the API key unless asked. The API key is never logged.
/// </summary>
internal sealed partial class SettingsViewModel : ObservableObject
{
    private static readonly char[] lineBreaks = ['\r', '\n'];

    private readonly IScraperStore store;
    private readonly LocalisationService localisation;
    private readonly ILogger<SettingsViewModel> logger;

    /// <summary>Creates the editor; call <see cref="LoadAsync"/> to fill it.</summary>
    public SettingsViewModel(IScraperStore store, LocalisationService localisation, ILogger<SettingsViewModel> logger)
    {
        this.store = store;
        this.localisation = localisation;
        this.logger = logger;
        SaveCommand = new AsyncRelayCommand(SaveAsync, () => !IsScrapeRunning);
        AddCategoryCommand = new RelayCommand(AddCategory);
        RemoveCategoryCommand = new RelayCommand<SearchCategoryViewModel>(category => SearchCategories.Remove(category!));
        Show(ScraperConfiguration.Empty);
    }

    /// <summary>The Wallhaven site address.</summary>
    [ObservableProperty]
    public partial string BaseUrl { get; set; } = string.Empty;

    /// <summary>Put before a category's tag id to make its search path.</summary>
    [ObservableProperty]
    public partial string SearchStringPrefix { get; set; } = string.Empty;

    /// <summary>Put after a category's tag id.</summary>
    [ObservableProperty]
    public partial string SearchStringSuffix { get; set; } = string.Empty;

    /// <summary>The Top wallpapers path.</summary>
    [ObservableProperty]
    public partial string TopWallpapers { get; set; } = string.Empty;

    /// <summary>Whether a run scrapes Hot.</summary>
    [ObservableProperty]
    public partial bool RunHot { get; set; }

    /// <summary>Whether a run scrapes Top.</summary>
    [ObservableProperty]
    public partial bool RunTop { get; set; }

    /// <summary>Whether a run scrapes Categories.</summary>
    [ObservableProperty]
    public partial bool RunCategories { get; set; }

    /// <summary>The legacy root folder.</summary>
    [ObservableProperty]
    public partial string RootDirectory { get; set; } = string.Empty;

    /// <summary>The legacy save folder.</summary>
    [ObservableProperty]
    public partial string BaseSaveDirectory { get; set; } = string.Empty;

    /// <summary>The folder wallpapers are saved under.</summary>
    [ObservableProperty]
    public partial string BaseDirectory { get; set; } = string.Empty;

    /// <summary>The folder wallpapers with a famous tag are saved under.</summary>
    [ObservableProperty]
    public partial string BaseDirectoryFamous { get; set; } = string.Empty;

    /// <summary>The API key, bound only to a masked box.</summary>
    [ObservableProperty]
    public partial string ApiKey { get; set; } = string.Empty;

    /// <summary>The person categories, one per line.</summary>
    [ObservableProperty]
    public partial string PersonCategories { get; set; } = string.Empty;

    /// <summary>The famous people, one per line.</summary>
    [ObservableProperty]
    public partial string FamousPeople { get; set; } = string.Empty;

    /// <summary>The tag id typed for a new category.</summary>
    [ObservableProperty]
    public partial string NewCategoryTagId { get; set; } = string.Empty;

    /// <summary>The name typed for a new category.</summary>
    [ObservableProperty]
    public partial string NewCategoryName { get; set; } = string.Empty;

    /// <summary>Whether an export writes the API key. Off unless the user turns it on.</summary>
    [ObservableProperty]
    public partial bool IncludeApiKeyInExport { get; set; }

    /// <summary>
    /// Whether a scrape is running. Save and Import are refused meanwhile: they rewrite the search categories, and the editor's progress is older than
    /// the progress the run saves.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool IsScrapeRunning { get; set; }

    /// <summary>The outcome of the last load, save, import or export.</summary>
    [ObservableProperty]
    public partial string Status { get; private set; } = string.Empty;

    /// <summary>The search categories with their progress.</summary>
    public ObservableCollection<SearchCategoryViewModel> SearchCategories { get; } = [];

    /// <summary>Saves the edited configuration.</summary>
    public IAsyncRelayCommand SaveCommand { get; }

    /// <summary>Adds a category from <see cref="NewCategoryTagId"/> and <see cref="NewCategoryName"/>.</summary>
    public IRelayCommand AddCategoryCommand { get; }

    /// <summary>Removes the category passed as the parameter.</summary>
    public IRelayCommand<SearchCategoryViewModel> RemoveCategoryCommand { get; }

    /// <summary>Fills the editor from the database.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken)
        => Report(await store.LoadAsync(cancellationToken), "load", SettingsText.LoadFailed, loaded =>
        {
            Show(loaded);
            SettingsLog.Loaded(logger, loaded.SearchCategories.Count, loaded.Settings.ApiKey.IsSet);

            return string.Empty;
        });

    /// <summary>
    /// Saves the edited configuration to the database; does nothing while <see cref="IsScrapeRunning"/>. A web search path (<c>search?</c>) in the
    /// search prefix or Top path is rewritten to the API search and logged.
    /// </summary>
    public async Task SaveAsync(CancellationToken cancellationToken)
    {
        if (IsScrapeRunning) return;

        var configuration = WithApiSearchPaths(Current());
        Report(await store.SaveAsync(configuration, cancellationToken), "save", SettingsText.SaveFailed, _ =>
        {
            SearchStringPrefix = configuration.Settings.SearchStringPrefix;
            TopWallpapers = configuration.Settings.TopWallpapers;
            SettingsLog.Saved(logger, configuration.SearchCategories.Count, configuration.Settings.ApiKey.IsSet);

            return localisation.Get(SettingsText.Saved);
        });
    }

    /// <summary>
    /// Replaces the configuration with the one in <paramref name="path"/>, an old scraper file or an export, and saves it. Credentials in the file are
    /// never read. The current API key, person categories and famous people are kept when the file has none, and the current mode toggles are always kept.
    /// Web search paths are rewritten to the API search, as on save.
    /// </summary>
    public async Task ImportAsync(string path, CancellationToken cancellationToken)
    {
        if (IsScrapeRunning) return;

        var current = Current();
        var imported = (await ConfigurationFiles.ReadAsync(path, cancellationToken))
            .Bind(LegacyConfigurationImport.Parse)
            .Map(found => found with
            {
                Configuration = found.Configuration with
                {
                    Settings = (found.Configuration.Settings.ApiKey.IsSet ? found.Configuration.Settings : found.Configuration.Settings with { ApiKey = current.Settings.ApiKey })
                        with
                    { RunHot = current.Settings.RunHot, RunTop = current.Settings.RunTop, RunCategories = current.Settings.RunCategories },
                    PersonCategories = found.Configuration.PersonCategories.Count > 0 ? found.Configuration.PersonCategories : current.PersonCategories,
                    FamousPeople = found.Configuration.FamousPeople.Count > 0 ? found.Configuration.FamousPeople : current.FamousPeople
                }
            })
            .Map(found => found with { Configuration = WithApiSearchPaths(found.Configuration) });
        var saved = await imported.BindAsync(SaveImportedAsync);
        Report(saved, "import", SettingsText.ImportFailed, result =>
        {
            var configuration = result.Configuration;
            Show(configuration);
            SettingsLog.Imported(logger, configuration.SearchCategories.Count);

            return result.SkippedCategoryCount == 0
                ? localisation.Format(SettingsText.Imported, ("count", configuration.SearchCategories.Count))
                : localisation.Format(SettingsText.ImportedWithSkippedCategories, ("count", configuration.SearchCategories.Count), ("skipped", result.SkippedCategoryCount));
        });

        async Task<Result<LegacyConfigurationImportResult, ScraperError>> SaveImportedAsync(LegacyConfigurationImportResult result)
            => (await store.SaveAsync(result.Configuration, cancellationToken)).Map(_ => result);
    }

    /// <summary>Writes the edited configuration to <paramref name="path"/>, with the API key only when <see cref="IncludeApiKeyInExport"/> is on.</summary>
    public async Task ExportAsync(string path, CancellationToken cancellationToken)
    {
        var apiKey = IncludeApiKeyInExport ? ApiKeyExport.Include : ApiKeyExport.Exclude;
        Report(await ConfigurationFiles.WriteAsync(path, ConfigurationExport.ToJson(Current(), apiKey), cancellationToken), "export", SettingsText.ExportFailed, _ =>
        {
            SettingsLog.Exported(logger, apiKey == ApiKeyExport.Include);

            return localisation.Get(SettingsText.Exported);
        });
    }

    /// <summary>Shows and logs that the database could not be opened, so nothing was loaded.</summary>
    public void ReportStartupFailure(ScraperError error) => Report(new Fail<Unit, ScraperError>(error), "load", SettingsText.LoadFailed, _ => string.Empty);

    private void Report<T>(Result<T, ScraperError> result, string operation, LocalisationKey failure, Func<T, string> onSuccess)
        => Status = result.Match(onSuccess, error =>
        {
            SettingsLog.Failed(logger, operation, error.Reason);

            return localisation.Format(failure, ("reason", error.Reason));
        });

    private ScraperConfiguration WithApiSearchPaths(ScraperConfiguration configuration)
    {
        var settings = configuration.Settings;
        var rewritten = settings with { SearchStringPrefix = SearchPaths.ToApi(settings.SearchStringPrefix), TopWallpapers = SearchPaths.ToApi(settings.TopWallpapers) };
        if (rewritten.SearchStringPrefix != settings.SearchStringPrefix)
            SettingsLog.SearchPathRewritten(logger, nameof(ScraperSettings.SearchStringPrefix), settings.SearchStringPrefix, rewritten.SearchStringPrefix);
        if (rewritten.TopWallpapers != settings.TopWallpapers)
            SettingsLog.SearchPathRewritten(logger, nameof(ScraperSettings.TopWallpapers), settings.TopWallpapers, rewritten.TopWallpapers);

        return configuration with { Settings = rewritten };
    }

    private void AddCategory()
    {
        if (!long.TryParse(NewCategoryTagId, NumberStyles.None, CultureInfo.InvariantCulture, out var tagId))
        {
            Status = localisation.Get(SettingsText.Categories_InvalidTagId);
            return;
        }

        SearchCategories.Add(Row(new SearchCategory(new WallhavenTagId(tagId), NewCategoryName.Trim(), 0, 0, 0, true)));
        NewCategoryTagId = string.Empty;
        NewCategoryName = string.Empty;
    }

    private ScraperConfiguration Current() => new(
        new ScraperSettings(BaseUrl.Trim(), SearchStringPrefix.Trim(), SearchStringSuffix.Trim(), TopWallpapers.Trim(), RootDirectory.Trim(), BaseSaveDirectory.Trim(), BaseDirectory.Trim(), BaseDirectoryFamous.Trim(), new ApiKey(ApiKey.Trim()), RunHot, RunTop, RunCategories),
        [.. SearchCategories.Select(row => row.ToCategory())],
        [.. PersonCategories.Split(lineBreaks, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)],
        [.. FamousPeople.Split(lineBreaks, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)]);

    private void Show(ScraperConfiguration configuration)
    {
        var settings = configuration.Settings;
        BaseUrl = settings.BaseUrl;
        SearchStringPrefix = settings.SearchStringPrefix;
        SearchStringSuffix = settings.SearchStringSuffix;
        TopWallpapers = settings.TopWallpapers;
        RunHot = settings.RunHot;
        RunTop = settings.RunTop;
        RunCategories = settings.RunCategories;
        RootDirectory = settings.RootDirectory;
        BaseSaveDirectory = settings.BaseSaveDirectory;
        BaseDirectory = settings.BaseDirectory;
        BaseDirectoryFamous = settings.BaseDirectoryFamous;
        ApiKey = settings.ApiKey.Value;
        PersonCategories = string.Join(Environment.NewLine, configuration.PersonCategories);
        FamousPeople = string.Join(Environment.NewLine, configuration.FamousPeople);
        SearchCategories.Clear();
        foreach (var category in configuration.SearchCategories.OrderBy(category => category.Name, StringComparer.CurrentCultureIgnoreCase)) SearchCategories.Add(Row(category));
    }

    private SearchCategoryViewModel Row(SearchCategory category)
        => new(category, category.LastScraped is { } scraped
            ? localisation.Format(SettingsText.Categories_ProgressScraped, ("page", category.LastPageVisited), ("total", category.TotalPages), ("count", category.LastKnownImageCount), ("date", scraped))
            : localisation.Format(SettingsText.Categories_Progress, ("page", category.LastPageVisited), ("total", category.TotalPages), ("count", category.LastKnownImageCount)));
}
