using System.Collections.ObjectModel;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.UI.Localisation;
using AStarDev.CloudSync.UI.Navigation;
using AStarDev.FunctionalParadigm;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using AStarDev.CloudSync.UI.Connection;
using AStarDev.CloudSync.UI.Presentation;
using AStarDev.CloudSync.UI.SyncScopes;
using AStarDev.CloudSync.UI.Platform;

namespace AStarDev.CloudSync.UI.Providers;

/// <summary>The Providers screen: a card per connected account, a health summary, the add-provider journey, removal, and a renewal warning.</summary>
internal sealed partial class ProvidersViewModel : ViewModelBase, IScreen, IDisposable
{
    private readonly ILocalisationService localisation;
    private readonly AccountsViewModel accounts;
    private readonly ConnectionViewModel connection;
    private readonly Func<INavigationService> navigation;
    private readonly IProviderCatalogue catalogue;
    private readonly IProviderInsightsSource insights;
    private readonly IUriLauncher launcher;
    private readonly CancellationTokenSource lifetime = new();

    /// <summary>Builds the screen with the given provider metadata and figures. Used by the application composition, which registers screens by assembly scan.</summary>
    /// <param name="localisation">Supplies every text.</param>
    /// <param name="connect">Performs the sign-in of the add journey.</param>
    /// <param name="accounts">The connected accounts the cards mirror.</param>
    /// <param name="navigation">Reaches the navigation service.</param>
    /// <param name="catalogue">The provider metadata registry.</param>
    /// <param name="insights">The per-account figures.</param>
    /// <param name="launcher">Opens the help link of an error in the browser.</param>
    /// <param name="folders">The remote folder tree of the sync root step.</param>
    /// <param name="selection">The ticked folders and local folder of the sync root step.</param>
    /// <param name="connection">Holds the queue the daemon pushed; each card's running count follows it.</param>
    public ProvidersViewModel(ILocalisationService localisation, ConnectViewModel connect, AccountsViewModel accounts, Func<INavigationService> navigation, IProviderCatalogue catalogue, IProviderInsightsSource insights, IUriLauncher launcher, FolderTreeViewModel folders, ScopeSelectionViewModel selection, ConnectionViewModel connection)
    {
        this.localisation = localisation;
        this.connection = connection;
        this.accounts = accounts;
        this.navigation = navigation;
        this.catalogue = catalogue;
        this.insights = insights;
        this.launcher = launcher;
        Connect = connect;
        Add = new AddProviderViewModel(connect, catalogue, localisation, folders, selection);
        HealthSummary = BuildSummary();
        accounts.Accounts.CollectionChanged += (_, _) =>
        {
            Rebuild();
            _ = LoadAsync(lifetime.Token);
        };
        connect.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ConnectViewModel.ErrorMessage)) ShowError();
        };
        accounts.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(AccountsViewModel.ErrorMessage)) ShowError();
        };
        connection.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ConnectionViewModel.Queue)) ShowRunning();
        };
    }

    /// <inheritdoc/>
    public ScreenId Id => ScreenId.Providers;

    /// <inheritdoc/>
    public string Title => localisation.Get(ProvidersText.Title);

    /// <inheritdoc/>
    public string Glyph => localisation.Get(ProvidersText.Glyph);

    /// <inheritdoc/>
    public void OnNavigatedTo(string? targetId) => _ = LoadAsync(lifetime.Token);

    /// <inheritdoc/>
    public void Dispose() => lifetime.Cancel(); // Not disposed: a late account list still reads lifetime.Token.

    /// <summary>Busy state of the sign-in, which the view shows as a progress bar.</summary>
    public ConnectViewModel Connect { get; }

    /// <summary>Busy state of disconnect and reconnect requests.</summary>
    public AccountsViewModel Accounts => accounts;

    /// <summary>The add-provider journey.</summary>
    public AddProviderViewModel Add { get; }

    /// <summary>One card per connected account, oldest connection first. Rebuilt whenever the account list changes.</summary>
    public ObservableCollection<ProviderCardViewModel> Cards { get; } = [];

    /// <summary>How many accounts are in each <see cref="ProviderHealth"/>, always listing all six states.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<ProviderHealthCount> HealthSummary { get; set; }

    /// <summary>The removal flow while one is open; <see langword="null"/> otherwise.</summary>
    [ObservableProperty]
    public partial RemoveProviderViewModel? Removal { get; set; }

    /// <summary>The latest failure with guidance, or <see langword="null"/> when the last requests worked.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial ProviderErrorViewModel? Error { get; set; }

    /// <summary>True while <see cref="Error"/> is set.</summary>
    public bool HasError => Error is not null;

    /// <summary>True while any account needs to sign in again. The warning stays until they do and never blocks the rest of the screen.</summary>
    public bool HasRenewalWarning => Cards.Any(card => card.CanReconnect);

    /// <summary>Names the accounts that need to sign in again.</summary>
    public string RenewalWarningText => localisation.Format(ProvidersText.Renewal_Warning, ("accounts", string.Join(", ", Cards.Where(card => card.CanReconnect).Select(card => card.AccountName))));

    /// <summary>Signs in again through the browser, from the warning or a card. Also exposed to the view as <c>RenewSignInCommand</c>.</summary>
    /// <param name="cancellationToken">Cancelling abandons the wait; the daemon may still finish the request.</param>
    [RelayCommand]
    public Task RenewSignInAsync(CancellationToken cancellationToken) => accounts.ReconnectAsync(cancellationToken);

    internal void Manage(AccountView account) => _ = navigation().Navigate(ScreenId.Settings, account.Id.ToString());

    internal void BeginRemove(AccountView account) => Removal = new RemoveProviderViewModel(
        localisation.Format(ProvidersText.Remove_Title, ("account", account.DisplayName)),
        cancellationToken => accounts.DisconnectAsync(account, cancellationToken),
        () => Removal = null,
        localisation.Get(ProvidersText.Remove_KeepsFiles),
        localisation.Get(ProvidersText.Remove_Recovery));

    private void ShowError()
    {
        var message = Connect.ErrorMessage ?? accounts.ErrorMessage;
        var traceId = Option.FromNullable(Connect.ErrorMessage is null ? accounts.ErrorTraceId : Connect.ErrorTraceId);
        var code = Connect.ErrorMessage is null ? accounts.ErrorCode : Connect.ErrorCode;
        Error = message is null ? null : new ProviderErrorViewModel(message, traceId, code, launcher, localisation, () => _ = navigation().Navigate(ScreenId.Diagnostics));
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        if (await insights.RefreshAsync(cancellationToken) is Ok<Unit, IpcError> && !cancellationToken.IsCancellationRequested) Rebuild();
    }

    private void Rebuild()
    {
        Add.Refresh();
        Cards.Clear();
        foreach (var account in accounts.Accounts.Select(card => card.Account)) Cards.Add(CreateCard(account));
        HealthSummary = BuildSummary();
        OnPropertyChanged(nameof(HasRenewalWarning));
        OnPropertyChanged(nameof(RenewalWarningText));
    }

    private ProviderCardViewModel CreateCard(AccountView account)
    {
        var figures = insights.Describe(account);

        return new ProviderCardViewModel(account, catalogue.Find(account.ProviderType), figures, HealthOf(account), this, localisation) { RunningText = RunningTextOf(account) };
    }

    private void ShowRunning()
    {
        foreach (var card in Cards)
        {
            card.RunningText = RunningTextOf(card.Account);
            card.Health = HealthOf(card.Account);
        }

        HealthSummary = BuildSummary();
    }

    private ProviderHealthViewModel HealthOf(AccountView account) => ProviderHealthViewModel.For(HealthStateOf(account), localisation);

    private ProviderHealth HealthStateOf(AccountView account)
    {
        if (account.State == AccountState.ReauthenticationRequired) return ProviderHealth.AuthenticationRequired;

        var reported = insights.Describe(account).Health;

        return reported == ProviderHealth.Healthy && RunningOf(account).Running > 0 ? ProviderHealth.Syncing : reported;
    }

    private string RunningTextOf(AccountView account)
    {
        var running = RunningOf(account);

        return localisation.Format(ProvidersText.Card_Running, ("running", running.Running), ("limit", running.MaxConcurrentOperations));
    }

    private AccountRunningView RunningOf(AccountView account)
        => connection.Queue.Accounts.Where(candidate => candidate.AccountId == account.Id).Concat([new AccountRunningView(account.Id, account.DisplayName, 0, account.MaxConcurrentOperations)]).First();

    private List<ProviderHealthCount> BuildSummary() => [.. Enum.GetValues<ProviderHealth>().Select(health => new ProviderHealthCount(ProviderHealthViewModel.For(health, localisation), Cards.Count(card => card.Health.Health == health)))];
}
