using System.ComponentModel;
using System.Globalization;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Diagnostics;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.CloudSync.Presentation.Notifications;
using AStarDev.CloudSync.Presentation.Theming;
using AStarDev.CloudSync.Presentation.Providers;
using AStarDev.CloudSync.Presentation.SyncScopes;
using AStarDev.FunctionalParadigm;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.CloudSync.Presentation.Settings;

/// <summary>
/// The Settings screen with its six categories. Synchronisation hosts the scope selection and job form, Providers links to the Providers screen,
/// Advanced lists the technical screens, Appearance holds the theme, Notifications the event switches, and General the retention periods.
/// Values live in the daemon: <see cref="LoadAsync"/> reads and applies them, <see cref="SaveAsync"/> sends what changed and applies it.
/// The navigation service is requested lazily, as is the notification service, because both are built from the screens, this one included.
/// Both come from the container, so a load or save asks for the notification service before it first waits: the container may be disposed by the time the daemon answers.
/// </summary>
internal sealed partial class SettingsViewModel(ILocalisationService localisation, Func<INavigationService> navigation, AccountSetupViewModels setup, Func<IIpcClient> createClient, IThemeService themes, Func<INotificationService> notifications) : ViewModelBase, IScreen, IDisposable
{
    private readonly CancellationTokenSource lifetime = new();
    private int loads;
    private readonly FolderTreeViewModel folders = setup.Folders;
    private readonly ScopeSelectionViewModel selection = setup.Selection;
    private readonly AccountsViewModel accounts = setup.Accounts;

    private static readonly ScreenId[] advancedScreens = [ScreenId.Metrics, ScreenId.Logs, ScreenId.Traces, ScreenId.Diagnostics];

    private Dictionary<string, string> saved = new()
    {
        [SettingKeys.Theme] = "Dark",
        [SettingKeys.Language] = LocalisationService.DefaultLanguage,
        [SettingKeys.NotifyOnConflict] = "true",
        [SettingKeys.NotifyOnError] = "true",
        [SettingKeys.NotifyOnCompletion] = "false",
        [SettingKeys.FolderScannedMutedAccounts] = "",
        [SettingKeys.AuditRetentionDays] = "90",
        [SettingKeys.TelemetryRetentionDays] = "7"
    };

    private readonly HashSet<Guid> folderScannedMuted = [];
    private readonly SemaphoreSlim sendingConcurrency = new(1, 1);
    private SettingsCategoryViewModel? selectedCategory;
    private bool restartRequested;
    private const int DefaultConcurrency = 4;

    private int storedConcurrency = DefaultConcurrency;
    private double concurrencyPosition = PositionOf(SetAccountConcurrency.AllowedValues, DefaultConcurrency);

    private readonly SemaphoreSlim sendingExtra = new(1, 1);
    private const int DefaultExtraOperations = 4;

    private int storedExtra = DefaultExtraOperations;
    private double extraPosition = PositionOf(SetSetting.ExtraParallelOperationsAllowedValues, DefaultExtraOperations);

    /// <summary>The theme chosen, one of <see cref="Themes"/>. Dark until the daemon's value is loaded; applied by <see cref="SaveAsync"/>.</summary>
    [ObservableProperty]
    public partial string Theme { get; set; } = "Dark";

    /// <summary>The languages that can be chosen, one per folder of texts.</summary>
    public IReadOnlyList<LanguageChoice> Languages { get; } = [.. localisation.Languages.Select(LanguageChoice.For)];

    /// <summary>The language chosen, one of <see cref="Languages"/>. The language in use until the daemon's value is loaded; applied by <see cref="SaveAsync"/>, which redraws the window in it.</summary>
    [ObservableProperty]
    public partial LanguageChoice Language { get; set; } = LanguageChoice.For(localisation.Language);

    /// <summary>Whether a new conflict notifies.</summary>
    [ObservableProperty]
    public partial bool NotifyOnConflict { get; set; } = true;

    /// <summary>Whether a failed operation notifies.</summary>
    [ObservableProperty]
    public partial bool NotifyOnError { get; set; } = true;

    /// <summary>Whether a finished sync notifies.</summary>
    [ObservableProperty]
    public partial bool NotifyOnCompletion { get; set; }

    /// <summary>One "folder scanned" switch per connected account, in the account list's order, each on unless the saved mute list holds the account.</summary>
    public IReadOnlyList<FolderScannedAccountViewModel> FolderScannedAccounts => [.. accounts.Accounts.Select(card => new FolderScannedAccountViewModel(card.Account.Id, card.DisplayName, folderScannedMuted))];

    /// <summary>Days audit entries are kept. The daemon rejects a value below 1 when saved.</summary>
    [ObservableProperty]
    public partial decimal AuditRetentionDays { get; set; } = 90;

    /// <summary>Days telemetry is kept. The daemon rejects a value below 1 when saved.</summary>
    [ObservableProperty]
    public partial decimal TelemetryRetentionDays { get; set; } = 7;

    /// <summary>Why the last load or save failed, worded for the user. <see langword="null"/> after one that worked.</summary>
    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    /// <summary>Whether the stop or restart request waits for the user's confirmation. The view then shows <see cref="DaemonConfirmationText"/> with Confirm and Cancel.</summary>
    [ObservableProperty]
    public partial bool IsDaemonConfirmationShown { get; set; }

    /// <summary>The question the user confirms or cancels: stop the daemon, or restart it.</summary>
    public string DaemonConfirmationText => localisation.Get(restartRequested ? SettingsText.Daemon_ConfirmRestart : SettingsText.Daemon_ConfirmStop);

    /// <summary>The themes that can be chosen.</summary>
    public IReadOnlyList<string> Themes => themes.Available;

    /// <inheritdoc/>
    public ScreenId Id => ScreenId.Settings;

    /// <inheritdoc/>
    public string Title => localisation.Get(SettingsText.Title);

    /// <inheritdoc/>
    public string Glyph => localisation.Get(SettingsText.Glyph);

    /// <summary>General, Providers, Synchronisation, Appearance, Notifications and Advanced, in that order.</summary>
    public IReadOnlyList<SettingsCategoryViewModel> Categories { get; private set; } = CategoriesIn(localisation);

    /// <summary>The category whose section is shown. General until changed; assigning <see langword="null"/> is ignored so the list can never leave the screen with no section.</summary>
    public SettingsCategoryViewModel SelectedCategory
    {
        get => selectedCategory ?? Categories[0];
        set
        {
            if (value is null || !SetProperty(ref selectedCategory, value)) return;

            NotifyCategoryChanged();
        }
    }

    private void NotifyCategoryChanged()
    {
        OnPropertyChanged(nameof(IsGeneral));
        OnPropertyChanged(nameof(IsProviders));
        OnPropertyChanged(nameof(IsSynchronisation));
        OnPropertyChanged(nameof(IsAppearance));
        OnPropertyChanged(nameof(IsNotifications));
        OnPropertyChanged(nameof(IsAdvanced));
    }

    /// <summary>True while the General section is shown.</summary>
    public bool IsGeneral => SelectedCategory.Category == SettingsCategory.General;

    /// <summary>True while the Providers section is shown.</summary>
    public bool IsProviders => SelectedCategory.Category == SettingsCategory.Providers;

    /// <summary>True while the Synchronisation section is shown.</summary>
    public bool IsSynchronisation => SelectedCategory.Category == SettingsCategory.Synchronisation;

    /// <summary>True while the Appearance section is shown.</summary>
    public bool IsAppearance => SelectedCategory.Category == SettingsCategory.Appearance;

    /// <summary>True while the Notifications section is shown.</summary>
    public bool IsNotifications => SelectedCategory.Category == SettingsCategory.Notifications;

    /// <summary>True while the Advanced section is shown.</summary>
    public bool IsAdvanced => SelectedCategory.Category == SettingsCategory.Advanced;

    /// <summary>Localised heading of the Advanced section.</summary>
    public string AdvancedHeading => localisation.Get(NavigationText.Advanced);

    /// <summary>Metrics, Logs, Traces and Diagnostics, in that order.</summary>
    public IReadOnlyList<DestinationViewModel> Advanced { get; private set; } = AdvancedIn(localisation);

    /// <inheritdoc/>
    /// <remarks>Also rebuilds <see cref="Categories"/> and <see cref="Advanced"/>, keeping the section shown.</remarks>
    public override void RefreshTexts()
    {
        var shown = SelectedCategory.Category;
        Categories = CategoriesIn(localisation);
        Advanced = AdvancedIn(localisation);
        selectedCategory = Categories.Single(category => category.Category == shown);
        base.RefreshTexts();
    }

    private static List<SettingsCategoryViewModel> CategoriesIn(ILocalisationService localisation) => [.. Enum.GetValues<SettingsCategory>().Select(category => new SettingsCategoryViewModel(category, localisation.Get(LocalisationKey.From($"Settings.Category.{category}"))))];

    private static List<DestinationViewModel> AdvancedIn(ILocalisationService localisation) => [.. advancedScreens.Select(id => new DestinationViewModel(id, localisation.Get(LocalisationKey.From($"{id}.Title")), localisation.Get(LocalisationKey.From($"{id}.Glyph"))))];

    /// <summary>The remote folders, expanded level by level.</summary>
    public FolderTreeViewModel Folders => folders;

    /// <summary>The ticked folders with the local folder, bootstrap mode and Create job button.</summary>
    public ScopeSelectionViewModel Selection => selection;

    /// <summary>The name of the account whose folders and job the Synchronisation section shows. Empty until that account and the account list are known.</summary>
    public string AccountName => ShownAccount().Match(account => account.DisplayName, () => string.Empty);

    /// <summary>The limits the concurrency slider offers, smallest first.</summary>
    public IReadOnlyList<int> ConcurrencyChoices => SetAccountConcurrency.AllowedValues;

    /// <summary>
    /// The concurrency slider's position: an index into <see cref="ConcurrencyChoices"/>, rounded and clamped to one of them. Moving it sends the shown account's new limit at once;
    /// a refusal lands in <see cref="ErrorMessage"/> and the slider goes back to the stored limit. Showing an account moves it without sending anything.
    /// </summary>
    public double ConcurrencyPosition
    {
        get => concurrencyPosition;
        set
        {
            if (!MoveConcurrency(value)) return;

            SendConcurrencyCommand.Execute(null);
        }
    }

    /// <summary>How many of the shown account's operations run at once, as chosen on the slider. 4 until an account is shown.</summary>
    public int MaxConcurrentOperations => ConcurrencyChoices[(int)concurrencyPosition];

    /// <summary>The slider's value in words, such as "6 at once".</summary>
    public string ConcurrencyText => localisation.Format(SettingsText.Synchronisation_ConcurrencyValue, ("count", MaxConcurrentOperations));

    /// <summary>True once the shown account is known, so the slider can be moved.</summary>
    public bool HasAccount => ShownAccount() is Option<AccountView>.Some;

    /// <summary>The numbers of extra operations the slider offers, smallest first.</summary>
    public IReadOnlyList<int> ExtraOperationsChoices => SetSetting.ExtraParallelOperationsAllowedValues;

    /// <summary>
    /// The extra operations slider's position: an index into <see cref="ExtraOperationsChoices"/>, rounded and clamped to one of them. Moving it sends the new number at once and the daemon uses it without a restart;
    /// a refusal lands in <see cref="ErrorMessage"/> and the slider goes back to the stored number. Loading the settings moves it without sending anything.
    /// </summary>
    public double ExtraOperationsPosition
    {
        get => extraPosition;
        set
        {
            if (!MoveExtra(value)) return;

            SendExtraOperationsCommand.Execute(null);
        }
    }

    /// <summary>How many operations, shared by all accounts, may run on top of the one every account with work always gets. 4 until the daemon's value is loaded.</summary>
    public int ExtraParallelOperations => ExtraOperationsChoices[(int)extraPosition];

    /// <summary>The extra operations slider's value in words, such as "4 extra".</summary>
    public string ExtraOperationsText => localisation.Format(SettingsText.Synchronisation_ExtraOperationsValue, ("count", ExtraParallelOperations));

    /// <summary>True while <see cref="ExtraParallelOperations"/> is 0, when every account runs one operation at a time whatever its own limit; the view then shows <see cref="AccountLimitsIgnoredText"/>.</summary>
    public bool AreAccountLimitsIgnored => ExtraParallelOperations == 0;

    /// <summary>Tells the user that account limits above 1 have no effect while there are no extra operations.</summary>
    public string AccountLimitsIgnoredText => localisation.Get(SettingsText.Synchronisation_AccountLimitsIgnored);

    /// <summary>Reads every setting from the daemon, shows it and applies the theme and notification preferences. A failure keeps what is shown and lands in <see cref="ErrorMessage"/>.</summary>
    /// <param name="cancellationToken">Cancelling abandons the wait and surfaces as <see cref="OperationCanceledException"/>. <see cref="Dispose"/> also abandons it, but then the load just ends, applying nothing.</param>
    /// <remarks>When loads overlap, only the latest one is shown. Exposed to the view as <c>LoadCommand</c>, which has no cancellation of its own, so a screen opened while a load is in flight never ends it with an exception nobody catches.</remarks>
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        if (lifetime.IsCancellationRequested) return;

        var load = Interlocked.Increment(ref loads);
        var notifier = notifications();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token);

        try
        {
            await using var client = createClient();
            var fetched = await FetchAsync(client, linked.Token);
            linked.Token.ThrowIfCancellationRequested();
            if (load != Volatile.Read(ref loads)) return;

            ErrorMessage = fetched.Match(view => Show(view, notifier), fail => Option.Some(fail.Message)).ToNullable();
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
        {
            // The UI is shutting down; a command's rethrow of this on a thread pool thread would end the process.
        }
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task Load() => LoadAsync(CancellationToken.None);

    /// <summary>Abandons every load in flight and makes later ones do nothing.</summary>
    public void Dispose() => lifetime.Cancel();

    /// <summary>
    /// Sends every setting that differs from the daemon's value, then applies the theme and notification preferences. A value the daemon declines stops the save, lands in <see cref="ErrorMessage"/> and applies nothing;
    /// values sent before it stay saved.
    /// </summary>
    /// <param name="cancellationToken">Cancelling abandons the wait and surfaces as <see cref="OperationCanceledException"/>.</param>
    [RelayCommand]
    public async Task SaveAsync(CancellationToken cancellationToken)
    {
        var notifier = notifications();
        await using var client = createClient();

        ErrorMessage = (await SendChangesAsync(client, cancellationToken)).Match(_ => Apply(notifier), fail => Option.Some(fail.Message)).ToNullable();
    }

    /// <inheritdoc/>
    /// <remarks>
    /// A target that is an account id opens the Synchronisation section on that account, as the Providers screen's Manage does. Without one the account shown last stays, or the first account's job until one is chosen.
    /// Either way the settings and the account's job are read afresh.
    /// </remarks>
    public void OnNavigatedTo(string? targetId)
    {
        WatchShownAccount();
        if (Guid.TryParse(targetId, out var accountId)) ShowAccount(accountId);

        LoadCommand.Execute(null);
        selection.RefreshCommand.Execute(null);
    }

    private void ShowAccount(Guid accountId)
    {
        selection.AccountId = accountId;
        SelectedCategory = Categories.Single(category => category.Category == SettingsCategory.Synchronisation);
    }

    /// <summary>
    /// Sends the limit on the slider for the shown account, unless the daemon already holds it. Sends run one at a time and each sends the slider's latest value, so a quick drag ends on the value it stopped at.
    /// A refusal or an unreachable daemon lands in <see cref="ErrorMessage"/> and moves the slider back to the stored limit. Exposed to the view as <c>SendConcurrencyCommand</c>, whose sends may overlap.
    /// </summary>
    /// <param name="cancellationToken">Cancelling abandons the wait and surfaces as <see cref="OperationCanceledException"/>; the daemon may still store the limit.</param>
    public async Task SendConcurrencyAsync(CancellationToken cancellationToken)
    {
        await sendingConcurrency.WaitAsync(cancellationToken);

        try
        {
            if (ShownAccount() is not Option<AccountView>.Some account || MaxConcurrentOperations == storedConcurrency) return;

            var wanted = MaxConcurrentOperations;
            await using var client = createClient();

            ErrorMessage = (await SendLimitAsync(client, account.Value, wanted, cancellationToken)).Match(_ => Stored(wanted), fail => Option.Some(Refused(fail.Message))).ToNullable();
        }
        finally
        {
            sendingConcurrency.Release();
        }
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task SendConcurrency() => SendConcurrencyAsync(CancellationToken.None);

    private async Task<Result<Unit, ConnectFailure>> SendLimitAsync(IIpcClient client, AccountView account, int wanted, CancellationToken cancellationToken)
        => await client.ConnectAsync(cancellationToken).MapErrorAsync(ConnectFailure.From).BindAsync(_ => SendLimitCommandAsync(client, account, wanted, cancellationToken));

    private async Task<Result<Unit, ConnectFailure>> SendLimitCommandAsync(IIpcClient client, AccountView account, int wanted, CancellationToken cancellationToken)
        => (await client.SendAsync(new SetAccountConcurrency(account.Id, wanted), cancellationToken)
            .MapErrorAsync(ConnectFailure.From))
            .Bind(sent => sent.Outcome == CommandOutcome.Accepted ? Result.Success<Unit, ConnectFailure>(Unit.Instance) : Result.Failure<Unit, ConnectFailure>(ConnectFailure.Rejected(sent, localisation.Get(SettingsText.Synchronisation_ConcurrencyRejected))));

    private Option<string> Stored(int limit)
    {
        storedConcurrency = limit;
        accounts.RefreshCommand.Execute(null);

        return Option.None<string>();
    }

    private string Refused(string message)
    {
        MoveConcurrency(PositionOf(ConcurrencyChoices, storedConcurrency));

        return message;
    }

    private bool MoveConcurrency(double position)
    {
        if (!SetProperty(ref concurrencyPosition, Snapped(position, ConcurrencyChoices), nameof(ConcurrencyPosition))) return false;

        NotifyConcurrencyChanged();

        return true;
    }

    private void NotifyConcurrencyChanged()
    {
        OnPropertyChanged(nameof(MaxConcurrentOperations));
        OnPropertyChanged(nameof(ConcurrencyText));
    }

    private static double PositionOf(IReadOnlyList<int> choices, int value) => Math.Max(0, choices.ToList().IndexOf(value));

    private static double Snapped(double position, IReadOnlyList<int> choices) => Math.Clamp(Math.Round(position), 0, choices.Count - 1);

    /// <summary>
    /// Sends the number of extra operations on the slider, unless the daemon already holds it. Sends run one at a time and each sends the slider's latest value, so a quick drag ends on the value it stopped at.
    /// A refusal or an unreachable daemon lands in <see cref="ErrorMessage"/> and moves the slider back to the stored number. Exposed to the view as <c>SendExtraOperationsCommand</c>, whose sends may overlap.
    /// </summary>
    /// <param name="cancellationToken">Cancelling abandons the wait and surfaces as <see cref="OperationCanceledException"/>; the daemon may still store the number.</param>
    public async Task SendExtraOperationsAsync(CancellationToken cancellationToken)
    {
        await sendingExtra.WaitAsync(cancellationToken);

        try
        {
            if (ExtraParallelOperations == storedExtra) return;

            var wanted = ExtraParallelOperations;
            await using var client = createClient();

            ErrorMessage = (await SendExtraAsync(client, wanted, cancellationToken)).Match(_ => StoredExtra(wanted), fail => Option.Some(RefusedExtra(fail.Message))).ToNullable();
        }
        finally
        {
            sendingExtra.Release();
        }
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task SendExtraOperations() => SendExtraOperationsAsync(CancellationToken.None);

    private async Task<Result<Unit, ConnectFailure>> SendExtraAsync(IIpcClient client, int wanted, CancellationToken cancellationToken)
        => await client.ConnectAsync(cancellationToken).MapErrorAsync(ConnectFailure.From).BindAsync(_ => SendExtraCommandAsync(client, wanted, cancellationToken));

    private async Task<Result<Unit, ConnectFailure>> SendExtraCommandAsync(IIpcClient client, int wanted, CancellationToken cancellationToken)
        => (await client.SendAsync(new SetSetting(SettingKeys.ExtraParallelOperations, wanted.ToString(CultureInfo.InvariantCulture)), cancellationToken)
            .MapErrorAsync(ConnectFailure.From))
            .Bind(sent => sent.Outcome == CommandOutcome.Accepted ? Result.Success<Unit, ConnectFailure>(Unit.Instance) : Result.Failure<Unit, ConnectFailure>(ConnectFailure.Rejected(sent, localisation.Get(SettingsText.Synchronisation_ExtraOperationsRejected))));

    private Option<string> StoredExtra(int extra)
    {
        storedExtra = extra;

        return Option.None<string>();
    }

    private string RefusedExtra(string message)
    {
        MoveExtra(PositionOf(ExtraOperationsChoices, storedExtra));

        return message;
    }

    private void ShowStoredExtra(SettingsView view)
    {
        storedExtra = Extra(view, storedExtra);
        MoveExtra(PositionOf(ExtraOperationsChoices, storedExtra));
    }

    private static int Extra(SettingsView view, int fallback)
        => view.Values.TryGetValue(SettingKeys.ExtraParallelOperations, out var text) && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var extra) && SetSetting.ExtraParallelOperationsAllowedValues.Contains(extra) ? extra : fallback;

    private bool MoveExtra(double position)
    {
        if (!SetProperty(ref extraPosition, Snapped(position, ExtraOperationsChoices), nameof(ExtraOperationsPosition))) return false;

        NotifyExtraOperationsChanged();

        return true;
    }

    private void NotifyExtraOperationsChanged()
    {
        OnPropertyChanged(nameof(ExtraParallelOperations));
        OnPropertyChanged(nameof(ExtraOperationsText));
        OnPropertyChanged(nameof(AreAccountLimitsIgnored));
    }

    private Option<AccountView> ShownAccount() => Option.FromNullable(accounts.Accounts.FirstOrDefault(card => card.Account.Id == selection.AccountId)).Map(card => card.Account);

    private void WatchShownAccount()
    {
        selection.PropertyChanged -= SelectionChanged;
        selection.PropertyChanged += SelectionChanged;
        accounts.Accounts.CollectionChanged -= AccountsChanged;
        accounts.Accounts.CollectionChanged += AccountsChanged;
        ShowStoredAccount();
    }

    private void SelectionChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(ScopeSelectionViewModel.AccountId)) ShowStoredAccount();
    }

    private void AccountsChanged(object? sender, EventArgs args) => ShowStoredAccount();

    private void ShowStoredAccount()
    {
        if (ShownAccount() is Option<AccountView>.Some account)
        {
            storedConcurrency = account.Value.MaxConcurrentOperations;
            MoveConcurrency(PositionOf(ConcurrencyChoices, storedConcurrency));
        }

        OnPropertyChanged(nameof(AccountName));
        OnPropertyChanged(nameof(HasAccount));
        OnPropertyChanged(nameof(FolderScannedAccounts));
    }

    private (string Name, string Value)[] Current() =>
    [
        (SettingKeys.Theme, Theme),
        (SettingKeys.Language, Language.Code),
        (SettingKeys.NotifyOnConflict, Flag(NotifyOnConflict)),
        (SettingKeys.NotifyOnError, Flag(NotifyOnError)),
        (SettingKeys.NotifyOnCompletion, Flag(NotifyOnCompletion)),
        (SettingKeys.FolderScannedMutedAccounts, string.Join(',', folderScannedMuted.Order())),
        (SettingKeys.AuditRetentionDays, Days(AuditRetentionDays)),
        (SettingKeys.TelemetryRetentionDays, Days(TelemetryRetentionDays))
    ];

    private static string Flag(bool value) => value ? "true" : "false";

    private static string Days(decimal value) => decimal.Round(value).ToString("0", CultureInfo.InvariantCulture);

    private static async Task<Result<SettingsView, ConnectFailure>> FetchAsync(IIpcClient client, CancellationToken cancellationToken)
        => await client.ConnectAsync(cancellationToken).MapErrorAsync(ConnectFailure.From).BindAsync(_ => QueryAsync(client, cancellationToken));

    private static async Task<Result<SettingsView, ConnectFailure>> QueryAsync(IIpcClient client, CancellationToken cancellationToken)
        => await client.QueryAsync(new GetSettings(), cancellationToken).MapErrorAsync(ConnectFailure.From);

    private async Task<Result<Unit, ConnectFailure>> SendChangesAsync(IIpcClient client, CancellationToken cancellationToken)
    {
        if (await client.ConnectAsync(cancellationToken) is Fail<Unit, IpcError> unreachable) return new Fail<Unit, ConnectFailure>(ConnectFailure.From(unreachable.Error));

        foreach (var (name, value) in Current().Where(setting => saved[setting.Name] != setting.Value))
        {
            if (await SendAsync(client, name, value, cancellationToken) is Fail<Unit, ConnectFailure> failure) return failure;

            saved[name] = value;
        }

        return new Ok<Unit, ConnectFailure>(Unit.Instance);
    }

    private async Task<Result<Unit, ConnectFailure>> SendAsync(IIpcClient client, string name, string value, CancellationToken cancellationToken)
        => (await client.SendAsync(new SetSetting(name, value), cancellationToken)
            .MapErrorAsync(ConnectFailure.From))
            .Bind(sent => sent.Outcome == CommandOutcome.Accepted ? Result.Success<Unit, ConnectFailure>(Unit.Instance) : Result.Failure<Unit, ConnectFailure>(ConnectFailure.Rejected(sent, localisation.Get(SettingsText.SaveRejected))));

    private Option<string> Show(SettingsView view, INotificationService notifier)
    {
        Theme = Text(view, SettingKeys.Theme, Theme);
        Language = ChoiceFor(Text(view, SettingKeys.Language, Language.Code));
        NotifyOnConflict = Flag(view, SettingKeys.NotifyOnConflict, NotifyOnConflict);
        NotifyOnError = Flag(view, SettingKeys.NotifyOnError, NotifyOnError);
        NotifyOnCompletion = Flag(view, SettingKeys.NotifyOnCompletion, NotifyOnCompletion);
        ShowMuted(view);
        AuditRetentionDays = Number(view, SettingKeys.AuditRetentionDays, AuditRetentionDays);
        TelemetryRetentionDays = Number(view, SettingKeys.TelemetryRetentionDays, TelemetryRetentionDays);
        saved = Current().ToDictionary(setting => setting.Name, setting => setting.Value);
        ShowStoredExtra(view);

        return Apply(notifier);
    }

    private void ShowMuted(SettingsView view)
    {
        folderScannedMuted.Clear();
        folderScannedMuted.UnionWith(AccountIds(Text(view, SettingKeys.FolderScannedMutedAccounts, string.Empty)));
        OnPropertyChanged(nameof(FolderScannedAccounts));
    }

    private static IEnumerable<Guid> AccountIds(string text) => text.Split(',', StringSplitOptions.RemoveEmptyEntries).Where(id => Guid.TryParse(id, out _)).Select(Guid.Parse);

    private static string Text(SettingsView view, string name, string fallback) => view.Values.GetValueOrDefault(name, fallback);

    private static bool Flag(SettingsView view, string name, bool fallback) => view.Values.TryGetValue(name, out var text) && bool.TryParse(text, out var value) ? value : fallback;

    private static decimal Number(SettingsView view, string name, decimal fallback) => view.Values.TryGetValue(name, out var text) && int.TryParse(text, out var value) ? value : fallback;

    private LanguageChoice ChoiceFor(string code) => Languages.FirstOrDefault(choice => choice.Code == code, LanguageChoice.For(LocalisationService.DefaultLanguage));

    private Option<string> Apply(INotificationService notifier)
    {
        localisation.Use(Language.Code);
        notifier.Preferences = new NotificationPreferences(NotifyOnConflict, NotifyOnError, NotifyOnCompletion, folderScannedMuted.ToHashSet());

        return themes.Apply(Theme) is Fail<Unit, ThemeError> ? Option.Some(localisation.Format(SettingsText.ThemeFailed, ("theme", Theme))) : Option.None<string>();
    }

    /// <summary>Asks the user to confirm stopping the daemon. Nothing is sent until <see cref="ConfirmDaemonRequestAsync"/>.</summary>
    [RelayCommand]
    private void RequestStopDaemon() => AskToConfirm(restart: false);

    /// <summary>Asks the user to confirm restarting the daemon. Nothing is sent until <see cref="ConfirmDaemonRequestAsync"/>.</summary>
    [RelayCommand]
    private void RequestRestartDaemon() => AskToConfirm(restart: true);

    /// <summary>Withdraws the stop or restart request.</summary>
    [RelayCommand]
    private void CancelDaemonRequest() => IsDaemonConfirmationShown = false;

    /// <summary>Sends the confirmed stop or restart to the daemon. A refusal or an unreachable daemon lands in <see cref="ErrorMessage"/>; on success it is cleared and the daemon link goes down on its own.</summary>
    /// <param name="cancellationToken">Cancelling abandons the wait and surfaces as <see cref="OperationCanceledException"/>.</param>
    [RelayCommand]
    public async Task ConfirmDaemonRequestAsync(CancellationToken cancellationToken)
    {
        IsDaemonConfirmationShown = false;
        await using var client = createClient();

        ErrorMessage = await StopDaemonAsync(client, restartRequested, cancellationToken).MatchAsync(_ => (string?)null, fail => fail.Message);
    }

    private void AskToConfirm(bool restart)
    {
        restartRequested = restart;
        OnPropertyChanged(nameof(DaemonConfirmationText));
        IsDaemonConfirmationShown = true;
    }

    private async Task<Result<Unit, ConnectFailure>> StopDaemonAsync(IIpcClient client, bool restart, CancellationToken cancellationToken)
        => await client.ConnectAsync(cancellationToken).MapErrorAsync(ConnectFailure.From).BindAsync(_ => SendStopAsync(client, restart, cancellationToken));

    private async Task<Result<Unit, ConnectFailure>> SendStopAsync(IIpcClient client, bool restart, CancellationToken cancellationToken)
        => (await client.SendAsync(new StopDaemon(restart), cancellationToken)
            .MapErrorAsync(ConnectFailure.From))
            .Bind(sent => sent.Outcome == CommandOutcome.Accepted ? Result.Success<Unit, ConnectFailure>(Unit.Instance) : Result.Failure<Unit, ConnectFailure>(ConnectFailure.Rejected(sent, localisation.Get(SettingsText.Daemon_Rejected))));

    /// <summary>Opens the advanced screen named by the <see cref="ScreenId"/> parameter.</summary>
    [RelayCommand]
    private void OpenAdvanced(ScreenId screen) => navigation().Navigate(screen);

    /// <summary>Opens the Providers screen, where accounts are added, reconnected and removed.</summary>
    [RelayCommand]
    private void OpenProviders() => navigation().Navigate(ScreenId.Providers);
}
