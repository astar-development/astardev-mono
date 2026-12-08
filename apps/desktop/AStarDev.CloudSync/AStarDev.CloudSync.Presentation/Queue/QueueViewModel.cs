using System.Collections.ObjectModel;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Application;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Home;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.CloudSync.Presentation.Operations;
using AStarDev.CloudSync.Presentation.Platform;
using AStarDev.FunctionalParadigm;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.CloudSync.Presentation.Queue;

/// <summary>The Queue screen: the daemon's dead-lettered operations with Retry and Ignore, one at a time or all at once, a details panel for one of them, and a pointer to the Conflicts screen. It never resolves conflicts.</summary>
internal sealed class QueueViewModel : OperationListViewModel, IScreen
{
    private readonly ILocalisationService localisation;
    private readonly ICultureService culture;
    private readonly Func<IIpcClient> createClient;
    private readonly ConnectionViewModel connection;
    private readonly IUriLauncher launcher;
    private string? errorMessage;
    private ResolveAllDeadLetters? pendingResolveAll;
    private ResolutionChoice selectedResolution;
    private CancellationTokenSource refresh = new();

    /// <summary>Creates the screen with no filters and starts following the dead letters and the queue the daemon reported.</summary>
    /// <param name="localisation">Supplies every text.</param>
    /// <param name="culture">Formats every date, time and number.</param>
    /// <param name="createClient">Creates a fresh client per decision; one client is one connection.</param>
    /// <param name="connection">Holds the dead letters and the queue the daemon reported; the screen rebuilds its rows whenever they change.</param>
    /// <param name="launcher">Opens the help link of a dead-lettered error in the browser.</param>
    public QueueViewModel(ILocalisationService localisation, ICultureService culture, Func<IIpcClient> createClient, ConnectionViewModel connection, IUriLauncher launcher)
        : base(localisation, culture, [OperationStatus.Pending, OperationStatus.Running], false)
    {
        this.localisation = localisation;
        this.culture = culture;
        this.createClient = createClient;
        this.connection = connection;
        this.launcher = launcher;
        LoadMoreCommand = new AsyncRelayCommand(LoadMoreAsync);
        RequestResolveAllCommand = new AsyncRelayCommand(RequestResolveAllAsync);
        ConfirmResolveAllCommand = new AsyncRelayCommand(ConfirmResolveAllAsync);
        CancelResolveAllCommand = new RelayCommand(() => Ask(null));
        CloseDeadLetterDetailsCommand = new RelayCommand(() => Inspect(null));
        ResolutionChoices = ChoicesIn(localisation);
        selectedResolution = ResolutionChoices[0];
        connection.DeadLetters.CollectionChanged += (_, _) => Rebuild();
        Rebuild();
        FollowQueue(connection, ShowCounts);
    }

    /// <inheritdoc/>
    /// <remarks>Running operations show above pending ones, each group newest queued first.</remarks>
    protected override IEnumerable<OperationEntry> Order(IEnumerable<OperationEntry> entries)
        => entries.OrderByDescending(entry => entry.Status == OperationStatus.Running).ThenByDescending(entry => entry.Timestamp);

    /// <inheritdoc/>
    public ScreenId Id => ScreenId.Queue;

    /// <inheritdoc/>
    public string Title => localisation.Get(QueueText.Title);

    /// <inheritdoc/>
    public string Glyph => localisation.Get(QueueText.Glyph);

    /// <summary>How many operations are in each status, as colour, icon and text, from the daemon's counts. Statuses with none are left out.</summary>
    public IReadOnlyList<StatusIndicatorViewModel> StatusCounts { get; private set; } = [];

    /// <summary>Each account's running operations against its limit, in the order the daemon reported the accounts, so every account's progress shows beside the total in <see cref="StatusCounts"/>. Empty before the daemon has reported.</summary>
    public IReadOnlyList<string> AccountsRunning { get; private set; } = [];

    /// <summary>Text pointing the user to the Conflicts screen, the only place conflicts are resolved.</summary>
    public string ConflictsNote => localisation.Get(QueueText.ConflictsNote);

    /// <summary>The operations that gave up loaded so far, in claim order, each with Retry, Ignore and Details.</summary>
    public ObservableCollection<DeadLetterRowViewModel> DeadLetters { get; } = [];

    /// <summary>Whether any operation waits for a decision, so the section can hide itself when none does.</summary>
    public bool HasDeadLetters => DeadLetters.Count > 0;

    /// <summary>Reads the page of dead letters after those shown and adds it below them.</summary>
    public IAsyncRelayCommand LoadMoreCommand { get; }

    /// <summary>True while the daemon holds more dead letters than those shown, so the view offers <see cref="LoadMoreCommand"/>.</summary>
    public bool CanLoadMore => DeadLetters.Count < connection.DeadLettersTotal;

    /// <summary>Label of the button that loads more dead letters.</summary>
    public string MoreText => localisation.Get(QueueText.DeadLetters_More);

    /// <summary>Heading of the dead-letter section.</summary>
    public string DeadLettersHeading => localisation.Get(QueueText.DeadLetters_Heading);

    /// <summary>Label of the button that tries an operation again.</summary>
    public string RetryText => localisation.Get(QueueText.DeadLetters_Retry);

    /// <summary>Label of the button that drops an operation.</summary>
    public string IgnoreText => localisation.Get(QueueText.DeadLetters_Ignore);

    /// <summary>Label of the button that shows an operation in the details panel.</summary>
    public string DetailsText => localisation.Get(QueueText.DeadLetters_Details);

    /// <summary>The dead-lettered operation shown in the details panel, or <see langword="null"/> when the panel is closed.</summary>
    public DeadLetterRowViewModel? DeadLetterDetails { get; private set; }

    /// <summary>True while the details panel shows an operation.</summary>
    public bool HasDeadLetterDetails => DeadLetterDetails is not null;

    /// <summary>Closes the details panel.</summary>
    public IRelayCommand CloseDeadLetterDetailsCommand { get; }

    /// <summary>Shows a dead-lettered operation in the details panel. Nothing is sent to the daemon.</summary>
    /// <param name="view">The operation to show.</param>
    public void ShowDetails(DeadLetterView view) => Inspect(RowFor(view));

    /// <summary>Every <see cref="DeadLetterResolution"/> the "Resolve all" dropdown offers, in the current language.</summary>
    public IReadOnlyList<ResolutionChoice> ResolutionChoices { get; private set; }

    /// <summary>The resolution chosen in the dropdown. A <see langword="null"/>, which the dropdown writes while its entries are replaced, is ignored.</summary>
    public ResolutionChoice SelectedResolution
    {
        get => selectedResolution;
        set
        {
            if (value is not null) SetProperty(ref selectedResolution, value);
        }
    }

    /// <summary>Label before the dropdown.</summary>
    public string ResolveAllLabel => localisation.Get(QueueText.DeadLetters_ResolveAll_Label);

    /// <summary>Label of the button that asks to resolve every dead letter.</summary>
    public string ResolveAllText => localisation.Get(QueueText.DeadLetters_ResolveAll_Button);

    /// <summary>Label of the button that confirms resolving every dead letter.</summary>
    public string ConfirmText => localisation.Get(QueueText.DeadLetters_ResolveAll_Yes);

    /// <summary>Label of the button that abandons resolving every dead letter.</summary>
    public string CancelText => localisation.Get(QueueText.DeadLetters_ResolveAll_No);

    /// <summary>True while waiting for the user to confirm or cancel resolving every dead letter.</summary>
    public bool IsConfirmingResolveAll => pendingResolveAll is not null;

    /// <summary>The question shown while <see cref="IsConfirmingResolveAll"/>, naming the resolution and how many operations it covers; empty otherwise.</summary>
    public string ResolveAllConfirmationText => pendingResolveAll is { } pending
        ? localisation.FormatCount(LocalisationKey.From($"Queue.DeadLetters.ResolveAll.Confirm.{pending.Resolution}"), pending.ExpectedTotal, ("count", culture.FormatNumber(pending.ExpectedTotal)))
        : string.Empty;

    /// <summary>Runs <see cref="RequestResolveAllAsync"/>.</summary>
    public IAsyncRelayCommand RequestResolveAllCommand { get; }

    /// <summary>Runs <see cref="ConfirmResolveAllAsync"/>.</summary>
    public IAsyncRelayCommand ConfirmResolveAllCommand { get; }

    /// <summary>Drops the question without resolving anything.</summary>
    public IRelayCommand CancelResolveAllCommand { get; }

    /// <summary>Reads how many dead letters the daemon holds now, then asks the user to confirm applying <see cref="SelectedResolution"/> to that many. Nothing is resolved here. Asks nothing when there are none or they cannot be read.</summary>
    /// <param name="cancellationToken">Cancelling abandons the wait and surfaces as <see cref="OperationCanceledException"/>.</param>
    public async Task RequestResolveAllAsync(CancellationToken cancellationToken)
    {
        var resolution = SelectedResolution.Value;
        await using var client = createClient();
        var result = await ConnectAsync(client, cancellationToken).BindAsync(_ => ListAsync(client, 0, cancellationToken));

        Show(result);
        if (result is Ok<DeadLettersView, ConnectFailure> ok) Ask(resolution, ok.Value.Total);
    }

    /// <summary>
    /// Sends the confirmed resolution with the confirmed count, then shows the dead letters that remain. When the daemon refuses because the count changed, nothing was resolved and the user is asked again with the new count.
    /// Any other refusal lands in <see cref="ErrorMessage"/>. Does nothing when nothing awaits confirmation, so confirming twice sends once.
    /// </summary>
    /// <param name="cancellationToken">Cancelling abandons the wait; the daemon may still finish the request.</param>
    public async Task ConfirmResolveAllAsync(CancellationToken cancellationToken)
    {
        if (pendingResolveAll is not { } command) return;

        Ask(null);
        await using var client = createClient();

        switch (await ConnectAsync(client, cancellationToken).BindAsync(_ => client.SendAsync(command, cancellationToken).MapErrorAsync(ConnectFailure.From)))
        {
            case Ok<CommandResult, ConnectFailure> sent:
                if (sent.Value.Outcome == CommandOutcome.Accepted) Inspect(null);
                var remaining = await ListAsync(client, 0, cancellationToken);
                Show(remaining);
                if (sent.Value.Outcome != CommandOutcome.Accepted && remaining is Ok<DeadLettersView, ConnectFailure> list) ExplainRefusal(command, list.Value.Total, sent.Value.Message);
                else if (sent.Value.Outcome != CommandOutcome.Accepted) ErrorMessage = sent.Value.Message ?? PresentationConstants.RequestRejectedText;
                break;
            case Fail<CommandResult, ConnectFailure> fail:
                ErrorMessage = fail.Error.Message;
                break;
        }
    }

    private void ExplainRefusal(ResolveAllDeadLetters refused, int total, string? reason)
    {
        var askAgain = total > 0 && total != refused.ExpectedTotal;
        ErrorMessage = askAgain ? localisation.Get(QueueText.DeadLetters_ResolveAll_Changed) : reason ?? PresentationConstants.RequestRejectedText;
        if (askAgain) Ask(refused.Resolution, total);
    }

    private void Ask(DeadLetterResolution resolution, int total) => Ask(total > 0 ? new ResolveAllDeadLetters(resolution, total) : null);

    private void Ask(ResolveAllDeadLetters? command)
    {
        pendingResolveAll = command;
        OnPropertyChanged(nameof(IsConfirmingResolveAll));
        OnPropertyChanged(nameof(ResolveAllConfirmationText));
    }

    /// <inheritdoc/>
    /// <remarks>Also rebuilds the dead-letter rows and the resolution choices, keeping the chosen resolution.</remarks>
    public override void RefreshTexts()
    {
        ResolutionChoices = ChoicesIn(localisation);
        selectedResolution = ResolutionChoices.First(choice => choice.Value == selectedResolution.Value);
        Rebuild();
        if (DeadLetterDetails is { } shown) ShowDetails(shown.View);
        base.RefreshTexts();
    }

    private static List<ResolutionChoice> ChoicesIn(ILocalisationService localisation)
        => [.. Enum.GetValues<DeadLetterResolution>().Select(resolution => new ResolutionChoice(resolution, localisation.Get(LocalisationKey.From($"Queue.DeadLetters.{resolution}"))))];

    /// <summary>Why the last decision failed, worded for the user. <see langword="null"/> after a decision that worked.</summary>
    public string? ErrorMessage
    {
        get => errorMessage;
        private set => SetProperty(ref errorMessage, value);
    }

    /// <summary>Starts reloading the dead letters from the daemon, replacing a reload still running, so an operation that gave up while the app was open shows without a restart.</summary>
    /// <param name="targetId">An operation id as text, as given by a deep link; null or unknown opens nothing.</param>
    public override void OnNavigatedTo(string? targetId)
    {
        refresh.Cancel();
        refresh = new CancellationTokenSource();
        _ = RefreshAsync(refresh.Token);
        base.OnNavigatedTo(targetId);
    }

    /// <summary>Replaces the dead letters shown with the daemon's first page. A failure keeps the dead letters shown and lands in <see cref="ErrorMessage"/>.</summary>
    /// <param name="cancellationToken">Cancelling abandons the wait and surfaces as <see cref="OperationCanceledException"/>.</param>
    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        await using var client = createClient();

        Show(await ConnectAsync(client, cancellationToken).BindAsync(_ => ListAsync(client, 0, cancellationToken)));
    }

    /// <summary>Asks the daemon to try a dead-lettered operation again, then shows the dead letters that remain. A refusal lands in <see cref="ErrorMessage"/>.</summary>
    /// <param name="operationId">The operation to retry.</param>
    /// <param name="cancellationToken">Cancelling abandons the wait; the daemon may still finish the request.</param>
    public Task RetryAsync(Guid operationId, CancellationToken cancellationToken) => DecideAsync(operationId, new RetryOperation(operationId), cancellationToken);

    /// <summary>Asks the daemon to drop a dead-lettered operation, then shows the dead letters that remain. A refusal lands in <see cref="ErrorMessage"/>.</summary>
    /// <param name="operationId">The operation to drop.</param>
    /// <param name="cancellationToken">Cancelling abandons the wait; the daemon may still finish the request.</param>
    public Task IgnoreAsync(Guid operationId, CancellationToken cancellationToken) => DecideAsync(operationId, new IgnoreOperation(operationId), cancellationToken);

    /// <summary>Opens a dead letter's help page in the browser. Does nothing when no browser could be started.</summary>
    /// <param name="page">The address to open.</param>
    /// <param name="cancellationToken">Cancelling abandons the request.</param>
    public Task OpenLinkAsync(Uri page, CancellationToken cancellationToken) => launcher.LaunchAsync(page, cancellationToken);

    /// <summary>Reads the page of dead letters after those shown and adds it to them. A failure keeps the dead letters shown and lands in <see cref="ErrorMessage"/>.</summary>
    /// <param name="cancellationToken">Cancelling abandons the wait and surfaces as <see cref="OperationCanceledException"/>.</param>
    public async Task LoadMoreAsync(CancellationToken cancellationToken)
    {
        await using var client = createClient();

        switch (await ConnectAsync(client, cancellationToken).BindAsync(_ => ListAsync(client, connection.DeadLetters.Count, cancellationToken)))
        {
            case Ok<DeadLettersView, ConnectFailure> ok:
                connection.AddDeadLetters(ok.Value);
                ErrorMessage = null;
                break;
            case Fail<DeadLettersView, ConnectFailure> fail:
                ErrorMessage = fail.Error.Message;
                break;
        }
    }

    private async Task DecideAsync(Guid operationId, ICommand command, CancellationToken cancellationToken)
    {
        await using var client = createClient();

        Show(await ConnectAsync(client, cancellationToken).BindAsync(_ => SendAndListAsync(client, command, () => CloseDetailsOf(operationId), cancellationToken)));
    }

    private static async Task<Result<Unit, ConnectFailure>> ConnectAsync(IIpcClient client, CancellationToken cancellationToken)
        => await client.ConnectAsync(cancellationToken).MapErrorAsync(ConnectFailure.From);

    private static async Task<Result<DeadLettersView, ConnectFailure>> SendAndListAsync(IIpcClient client, ICommand command, Action accepted, CancellationToken cancellationToken)
        => await client.SendAsync(command, cancellationToken).MapErrorAsync(ConnectFailure.From).BindAsync(sent =>
        {
            if (sent.Outcome != CommandOutcome.Accepted) return Task.FromResult(Result.Failure<DeadLettersView, ConnectFailure>(new ConnectFailure(sent.Message ?? PresentationConstants.RequestRejectedText)));

            accepted();

            return ListAsync(client, 0, cancellationToken);
        });

    private static async Task<Result<DeadLettersView, ConnectFailure>> ListAsync(IIpcClient client, int skip, CancellationToken cancellationToken)
        => await client.QueryAsync(new GetDeadLetters(skip), cancellationToken).MapErrorAsync(ConnectFailure.From);

    private void Show(Result<DeadLettersView, ConnectFailure> result)
    {
        switch (result)
        {
            case Ok<DeadLettersView, ConnectFailure> ok:
                connection.ReplaceDeadLetters(ok.Value);
                ErrorMessage = null;
                break;
            case Fail<DeadLettersView, ConnectFailure> fail:
                ErrorMessage = fail.Error.Message;
                break;
        }
    }

    private void ShowCounts(QueueView queue)
    {
        StatusCounts = [.. new[] { (OperationStatus.Pending, queue.Pending), (OperationStatus.Running, queue.Running), (OperationStatus.Completed, queue.Completed), (OperationStatus.Failed, queue.Failed) }
            .Where(count => count.Item2 > 0)
            .Select(count => new StatusIndicatorViewModel(OperationStatusLevel.Of(count.Item1), $"{localisation.Get(LocalisationKey.From($"Operations.Status.{count.Item1}"))}: {culture.FormatNumber(count.Item2)}"))];
        AccountsRunning = [.. queue.Accounts.Select(AccountRunningText)];
        OnPropertyChanged(nameof(StatusCounts));
        OnPropertyChanged(nameof(AccountsRunning));
    }

    private string AccountRunningText(AccountRunningView account)
        => localisation.Format(CommonText.Named, ("name", account.DisplayName), ("value", localisation.Format(CommonText.Running, ("running", account.Running), ("limit", account.MaxConcurrentOperations))));

    private DeadLetterRowViewModel RowFor(DeadLetterView view) => new(view, localisation, culture, this);

    private void Inspect(DeadLetterRowViewModel? row)
    {
        DeadLetterDetails = row;
        OnPropertyChanged(nameof(DeadLetterDetails));
        OnPropertyChanged(nameof(HasDeadLetterDetails));
    }

    private void CloseDetailsOf(Guid operationId)
    {
        if (DeadLetterDetails?.OperationId == operationId) Inspect(null);
    }

    // An unchanged operation keeps the same row, so a refresh does not drop the text the user has selected.
    private void FollowDetails()
    {
        if (DeadLetterDetails is not { } shown) return;

        var current = connection.DeadLetters.FirstOrDefault(deadLetter => deadLetter.OperationId == shown.OperationId);
        if (current is not null)
        {
            if (current != shown.View) ShowDetails(current);
        }
        // shortcut: only a list holding every dead letter proves one has gone, so with more than one page (500) an operation resolved elsewhere stays shown until closed; add a query by operation id if that matters.
        else if (connection.DeadLetters.Count >= connection.DeadLettersTotal) Inspect(null);
    }

    private void Rebuild()
    {
        DeadLetters.Clear();
        foreach (var deadLetter in connection.DeadLetters) DeadLetters.Add(RowFor(deadLetter));
        FollowDetails();
        OnPropertyChanged(nameof(HasDeadLetters));
        OnPropertyChanged(nameof(CanLoadMore));
        if (connection.DeadLettersTotal == 0 && IsConfirmingResolveAll) Ask(null);
    }
}
