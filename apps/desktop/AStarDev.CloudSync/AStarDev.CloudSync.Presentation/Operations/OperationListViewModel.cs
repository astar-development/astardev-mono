using System.Collections.ObjectModel;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Localisation;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.CloudSync.Presentation.Operations;

/// <summary>
/// The shared body of the Queue, Activity and History screens: a list of operations narrowed by provider, type, status, date range and path,
/// a details panel and an export that screens opt into. Starts empty; a screen fills it with <see cref="Load"/>.
/// </summary>
internal abstract class OperationListViewModel : ViewModelBase
{
    private readonly ILocalisationService localisation;
    private readonly ICultureService culture;
    private readonly IReadOnlyCollection<OperationStatus> statuses;
    private FilterChoice all;
    private IReadOnlyList<OperationRowViewModel> allRows = [];
    private IReadOnlyList<FilterChoice> providerChoices = [];
    private IReadOnlyList<FilterChoice> typeChoices = [];
    private string noMatchesText = string.Empty;
    private FilterChoice selectedProvider;
    private FilterChoice selectedType;
    private FilterChoice selectedStatus;
    private DateTime? dateFrom;
    private DateTime? dateTo;
    private string pathText = string.Empty;
    private readonly ReplaceableRows rows = new();
    private bool shown = true;
    private Action? deferredLoad;

    /// <summary>Creates an empty list for the operations whose status is in <paramref name="statuses"/>.</summary>
    /// <param name="localisation">Supplies every text.</param>
    /// <param name="culture">Formats every date, time and number.</param>
    /// <param name="statuses">The statuses this screen shows; the status filter offers only these.</param>
    /// <param name="showTools">False hides filters and export (the Queue is a read-only overview).</param>
    protected OperationListViewModel(ILocalisationService localisation, ICultureService culture, IReadOnlyCollection<OperationStatus> statuses, bool showTools)
    {
        this.localisation = localisation;
        this.culture = culture;
        this.statuses = statuses;
        ShowTools = showTools;
        all = AllIn(localisation);
        StatusChoices = StatusChoicesIn(localisation, all, statuses);
        selectedProvider = selectedType = selectedStatus = all;
        ClearFilters = new RelayCommand(Clear);
        Load([]);
    }

    /// <summary>The operations passing every filter, in the order <see cref="Order"/> gives (newest first unless a screen says otherwise). Updated in place when a filter changes.</summary>
    public ObservableCollection<OperationRowViewModel> Rows => rows;

    /// <summary>The panel showing one operation beside the list.</summary>
    public OperationDetailsViewModel Details { get; } = new();

    /// <summary>True when filters and export are shown.</summary>
    public bool ShowTools { get; }

    /// <summary>Provider filter entries; the first is "All".</summary>
    public IReadOnlyList<FilterChoice> ProviderChoices => providerChoices;

    /// <summary>Operation type filter entries; the first is "All".</summary>
    public IReadOnlyList<FilterChoice> TypeChoices => typeChoices;

    /// <summary>Status filter entries; the first is "All".</summary>
    public IReadOnlyList<FilterChoice> StatusChoices { get; private set; }

    /// <summary>The chosen provider filter.</summary>
    public FilterChoice SelectedProvider
    {
        get => selectedProvider;
        set => Set(ref selectedProvider, value);
    }

    /// <summary>The chosen operation type filter.</summary>
    public FilterChoice SelectedType
    {
        get => selectedType;
        set => Set(ref selectedType, value);
    }

    /// <summary>The chosen status filter.</summary>
    public FilterChoice SelectedStatus
    {
        get => selectedStatus;
        set => Set(ref selectedStatus, value);
    }

    /// <summary>First day to include, compared with the date of each operation; <see langword="null"/> is unbounded.</summary>
    public DateTime? DateFrom
    {
        get => dateFrom;
        set => Set(ref dateFrom, value);
    }

    /// <summary>Last day to include, inclusive; <see langword="null"/> is unbounded.</summary>
    public DateTime? DateTo
    {
        get => dateTo;
        set => Set(ref dateTo, value);
    }

    /// <summary>Text the affected path must contain, ignoring case; blank matches every path.</summary>
    public string PathText
    {
        get => pathText;
        set => Set(ref pathText, value ?? string.Empty);
    }

    /// <summary>Resets every filter, so every row shows again.</summary>
    public IRelayCommand ClearFilters { get; }

    /// <summary>True when filters leave no row.</summary>
    public bool HasNoRows => Rows.Count == 0;

    /// <summary>Label of the export button.</summary>
    public string ExportText => localisation.Get(OperationsText.Export);

    /// <summary>True when the screen can export, so the button is enabled and <see cref="ExportDisabledReason"/> is hidden.</summary>
    public bool CanExport { get; protected set; }

    /// <summary>Exports what the screen shows. Does nothing on a screen that cannot export.</summary>
    public IAsyncRelayCommand Export { get; protected set; } = new AsyncRelayCommand(() => Task.CompletedTask);

    /// <summary>Why export is disabled.</summary>
    public string ExportDisabledReason => localisation.Get(OperationsText.ExportDisabled);

    /// <summary>Text shown when no row shows: that no operation exists yet, or that the filters leave none.</summary>
    public string NoMatchesText
    {
        get => noMatchesText;
        private set => SetProperty(ref noMatchesText, value);
    }

    /// <summary>Opens the details panel for the row whose operation id is <paramref name="targetId"/>; an unknown or <see langword="null"/> id leaves the panel as it was.</summary>
    public virtual void OnNavigatedTo(string? targetId)
    {
        var match = allRows.FirstOrDefault(row => row.Entry.Id == targetId);
        if (match is not null) Details.Open(match);
    }

    /// <summary>While the screen is hidden a changed queue is only noted; showing it again builds the rows once, from the latest queue.</summary>
    /// <param name="isShown">True when the screen is now the one on show.</param>
    public void OnShownChanged(bool isShown)
    {
        shown = isShown;
        if (!shown) return;

        var load = deferredLoad;
        deferredLoad = null;
        load?.Invoke();
    }

    /// <inheritdoc/>
    /// <remarks>Also rebuilds the rows and every filter choice, keeping each filter's selection.</remarks>
    public override void RefreshTexts()
    {
        all = AllIn(localisation);
        StatusChoices = StatusChoicesIn(localisation, all, statuses);
        selectedStatus = Keep(StatusChoices, selectedStatus);
        Load([.. allRows.Select(row => row.Entry)]);
        base.RefreshTexts();
    }

    private static FilterChoice AllIn(ILocalisationService localisation) => new(localisation.Get(OperationsText.All), null);

    private static List<FilterChoice> StatusChoicesIn(ILocalisationService localisation, FilterChoice all, IReadOnlyCollection<OperationStatus> statuses)
        => [all, .. statuses.Select(status => new FilterChoice(localisation.Get(LocalisationKey.From($"Operations.Status.{status}")), status.ToString()))];

    /// <summary>Replaces every operation the list can show, keeping each filter that still has a matching choice and resetting the others to "All".</summary>
    /// <param name="entries">The operations in any order; they show in the order <see cref="Order"/> gives.</param>
    protected void Load(IReadOnlyList<OperationEntry> entries)
    {
        allRows = [.. Order(entries).Select(entry => new OperationRowViewModel(entry, localisation, culture))];
        providerChoices = [all, .. allRows.Select(row => row.Entry.Provider).Distinct().Select(name => new FilterChoice(name, name))];
        typeChoices = [all, .. allRows.Select(row => row.Entry.Type).Distinct().Select(type => new FilterChoice(localisation.Get(LocalisationKey.From($"Operations.Type.{type}")), type.ToString()))];
        selectedProvider = Keep(providerChoices, selectedProvider);
        selectedType = Keep(typeChoices, selectedType);
        NoMatchesText = localisation.Get(entries.Count == 0 ? OperationsText.Empty : OperationsText.NoMatches);
        OnPropertyChanged(nameof(ProviderChoices));
        OnPropertyChanged(nameof(TypeChoices));
        OnPropertyChanged(nameof(SelectedProvider));
        OnPropertyChanged(nameof(SelectedType));
        Refilter();
    }

    /// <summary>Orders the operations the list shows. Called from the constructor, so an override must not read instance state.</summary>
    /// <param name="entries">The operations in any order.</param>
    /// <returns>The operations newest first.</returns>
    protected virtual IEnumerable<OperationEntry> Order(IEnumerable<OperationEntry> entries) => entries.OrderByDescending(entry => entry.Timestamp);

    /// <summary>Shows the pending and running operations the daemon reported, now and after every change of <see cref="ConnectionViewModel.Queue"/>. A hidden screen builds no rows until <see cref="OnShownChanged"/> shows it.</summary>
    /// <param name="connection">Holds the queue the daemon reported.</param>
    /// <param name="changed">Called with the queue each time it is shown, so a screen can show more than the operations.</param>
    protected void FollowQueue(ConnectionViewModel connection, Action<QueueView> changed)
    {
        void LoadQueue() => Load([.. connection.Queue.Operations.Select(QueueEntries.ToEntry)]);

        void Show()
        {
            if (shown) LoadQueue();
            else
            {
                ForgetChoicesGoneFrom(connection.Queue);
                deferredLoad = LoadQueue;
            }

            changed(connection.Queue);
        }

        connection.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ConnectionViewModel.Queue)) Show();
        };
        Show();
    }

    private void ForgetChoicesGoneFrom(QueueView queue)
    {
        if (selectedProvider.Value is null && selectedType.Value is null) return;

        var entries = queue.Operations.Select(QueueEntries.ToEntry).ToList();
        if (!entries.Any(entry => Matches(selectedProvider, entry.Provider))) selectedProvider = all;
        if (!entries.Any(entry => Matches(selectedType, entry.Type.ToString()))) selectedType = all;
    }

    private FilterChoice Keep(IReadOnlyList<FilterChoice> choices, FilterChoice selected) => choices.FirstOrDefault(choice => choice.Value == selected.Value) ?? all;

    private void Set<T>(ref T field, T value)
    {
        if (!SetProperty(ref field, value)) return;

        Refilter();
    }

    private void Refilter()
    {
        rows.ReplaceWith(allRows.Where(Passes).ToList());
        OnPropertyChanged(nameof(HasNoRows));
    }

    private void Clear()
    {
        SelectedProvider = ProviderChoices[0];
        SelectedType = TypeChoices[0];
        SelectedStatus = StatusChoices[0];
        DateFrom = null;
        DateTo = null;
        PathText = string.Empty;
    }

    private bool Passes(OperationRowViewModel row)
    {
        var entry = row.Entry;
        var day = TimeZoneInfo.ConvertTime(entry.Timestamp, culture.TimeZone).Date;

        return Matches(selectedProvider, entry.Provider)
            && Matches(selectedType, entry.Type.ToString())
            && Matches(selectedStatus, entry.Status.ToString())
            && (dateFrom is null || day >= dateFrom.Value.Date)
            && (dateTo is null || day <= dateTo.Value.Date)
            && entry.Path.Contains(pathText, StringComparison.OrdinalIgnoreCase);
    }

    private static bool Matches(FilterChoice choice, string value) => choice.Value is null || choice.Value == value;
}
