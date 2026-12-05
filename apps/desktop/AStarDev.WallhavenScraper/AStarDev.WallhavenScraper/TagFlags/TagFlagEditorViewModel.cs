using AStarDev.FunctionalParadigm;
using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Database;
using AStarDev.WallhavenScraper.Localisation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace AStarDev.WallhavenScraper.TagFlags;

/// <summary>
/// The tag flag editor: every stored tag with its ignore, is name and famous flags, filtered by name. Save writes only the tags whose flags changed,
/// so a scrape that stored new tags meanwhile is not overwritten.
/// </summary>
internal sealed partial class TagFlagEditorViewModel : ObservableObject
{
    private readonly IScrapeStore store;
    private readonly LocalisationService localisation;
    private readonly ILogger<TagFlagEditorViewModel> logger;
    private IReadOnlyList<TagFlagRowViewModel> all = [];

    /// <summary>Creates the editor; call <see cref="LoadAsync"/> to fill it.</summary>
    public TagFlagEditorViewModel(IScrapeStore store, LocalisationService localisation, ILogger<TagFlagEditorViewModel> logger)
    {
        this.store = store;
        this.localisation = localisation;
        this.logger = logger;
        SaveCommand = new AsyncRelayCommand(SaveAsync);
    }

    /// <summary>Text the shown tags' names contain, ignoring case; empty shows every tag.</summary>
    [ObservableProperty]
    public partial string Filter { get; set; } = string.Empty;

    /// <summary>The tags shown: those matching <see cref="Filter"/>.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<TagFlagRowViewModel> Tags { get; private set; } = [];

    /// <summary>The outcome of the last load or save.</summary>
    [ObservableProperty]
    public partial string Status { get; private set; } = string.Empty;

    /// <summary>Saves the changed flags.</summary>
    public IAsyncRelayCommand SaveCommand { get; }

    /// <summary>Fills the editor with every stored tag, dropping unsaved edits.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        var loaded = await store.LoadAllTagFlagsAsync(cancellationToken);
        Status = loaded.Match(flags =>
        {
            all = [.. flags.Select(flag => new TagFlagRowViewModel(flag))];
            ApplyFilter();

            return localisation.Format(TagFlagsText.Loaded, ("count", all.Count));
        }, error => Failed("load", TagFlagsText.LoadFailed, error));
    }

    /// <summary>Saves the flags changed since the load or the last save.</summary>
    public async Task SaveAsync(CancellationToken cancellationToken)
    {
        var changed = all.Where(row => row.IsChanged).ToList();
        if (changed.Count == 0)
        {
            Status = localisation.Format(TagFlagsText.Saved, ("count", 0));
            return;
        }

        var saved = await store.SaveTagFlagsAsync([.. changed.Select(row => row.ToFlag())], cancellationToken);
        Status = saved.Match(_ =>
        {
            foreach (var row in changed) row.MarkSaved();
            TagFlagsLog.Saved(logger, changed.Count);

            return localisation.Format(TagFlagsText.Saved, ("count", changed.Count));
        }, error => Failed("save", TagFlagsText.SaveFailed, error));
    }

    partial void OnFilterChanged(string value) => ApplyFilter();

    private void ApplyFilter()
        => Tags = string.IsNullOrWhiteSpace(Filter) ? all : [.. all.Where(row => row.Name.Contains(Filter.Trim(), StringComparison.OrdinalIgnoreCase))];

    private string Failed(string operation, LocalisationKey message, ScraperError error)
    {
        TagFlagsLog.Failed(logger, operation, error.Reason);

        return localisation.Format(message, ("reason", error.Reason));
    }
}
