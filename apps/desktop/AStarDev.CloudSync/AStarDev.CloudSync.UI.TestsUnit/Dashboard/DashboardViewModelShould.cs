using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Dashboard;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.CloudSync.Presentation.Providers;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.UI.Navigation;
using AStarDev.CloudSync.UI.TestsUnit.Conflicts;
using AStarDev.CloudSync.UI.TestsUnit.Navigation;
using AStarDev.CloudSync.UI.TestsUnit.TestSupport;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.UI.TestsUnit.Dashboard;

public sealed class DashboardViewModelShould
{
    private sealed class FixedSource(DashboardSnapshot snapshot) : IDashboardSource
    {
        public Task<Result<DashboardSnapshot, IpcError>> GetSnapshotAsync(CancellationToken cancellationToken) => Task.FromResult<Result<DashboardSnapshot, IpcError>>(new Ok<DashboardSnapshot, IpcError>(snapshot));
    }

    private static readonly DateTimeOffset Moment = new(2026, 11, 21, 14, 32, 11, TimeSpan.Zero);

    private static DashboardSnapshot Snapshot(
        SyncHealth health,
        int conflicts = 0,
        int errors = 0,
        int warnings = 0,
        Option<ReconciliationStage>? stage = null,
        IPC.DashboardSetup setup = IPC.DashboardSetup.Ready,
        long pending = 1245,
        long running = 8,
        double rate = 4232,
        TimeSpan? remaining = null) => new(
        health,
        new(Option.Some(Moment), Option.Some(Moment), Option.Some(Moment)),
        new(183442, Option.Some(702144L), stage ?? Option.Some(ReconciliationStage.EnumerateRemoteState), Option.Some(rate), Option.Some(remaining ?? TimeSpan.FromMinutes(17))),
        [("OneDrive", ProviderHealth.Healthy)],
        new(pending, running, 181223, 0),
        new(conflicts, errors, warnings),
        [(DashboardOperation.Download, "Documents/Design.md")],
        [DashboardEvent.QueueDrained],
        setup);

    private static LocalisationService RealLocalisation(CultureService culture)
    {
        var strings = LocalisationCatalogue.Load(typeof(LocalisationCatalogue).Assembly, "en-GB").ShouldBeOfType<Ok<IReadOnlyDictionary<string, string>, LocalisationError>>().Value;

        return new LocalisationService(culture, new Dictionary<string, IReadOnlyDictionary<string, string>> { ["en-GB"] = strings }, "en-GB");
    }

    private static ConnectionViewModel Connected(FakeIpcClient? client = null)
        => new(() => client ?? new FakeIpcClient([], available: false), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1)) { State = ConnectionState.Connected };

    private static (DashboardViewModel Dashboard, NavigationService Navigation) Create(DashboardSnapshot? snapshot = null)
    {
        var culture = new CultureService("en-GB");
        var navigation = new NavigationService([.. Enum.GetValues<ScreenId>().Select(id => new FakeScreen(id))]);

        return (new DashboardViewModel(RealLocalisation(culture), culture, () => navigation, new FixedSource(snapshot ?? Snapshot(SyncHealth.Active)), Connected(), TimeProvider.System), navigation);
    }

    [Fact]
    public void accept_a_link_change_after_it_is_disposed()
    {
        var connection = Connected();
        var culture = new CultureService("en-GB");
        var dashboard = new DashboardViewModel(RealLocalisation(culture), culture, () => new FakeNavigationService(), new FixedSource(Snapshot(SyncHealth.Active)), connection, TimeProvider.System);
        dashboard.Dispose();
        connection.State = ConnectionState.Disconnected;

        Should.NotThrow(() => connection.State = ConnectionState.Connected);
        dashboard.IsDisconnected.ShouldBeTrue();
    }

    private static IEnumerable<string> AllTexts(DashboardViewModel dashboard) =>
    [
        dashboard.Title, dashboard.Glyph, dashboard.DisconnectedNotice, dashboard.Health.Headline, dashboard.Health.Summary, dashboard.Health.Indicator.Text,
        dashboard.LastCheckedText, dashboard.UpToDateText, dashboard.LastChangeSyncedText,
        dashboard.ProgressHeading, dashboard.ItemsAnalysedText, dashboard.PhaseText, dashboard.ThroughputText, dashboard.EstimatedRemainingText,
        dashboard.ProvidersHeading, dashboard.QueueHeading, dashboard.PendingText, dashboard.RunningText, dashboard.CompletedText, dashboard.FailedText,
        dashboard.AttentionHeading, dashboard.ConflictsText, dashboard.ErrorsText, dashboard.WarningsText, dashboard.ActivityHeading, dashboard.EventsHeading,
        ..dashboard.Stages.SelectMany(stage => new[] { stage.Name, stage.State }), ..dashboard.Providers.Select(provider => provider.Text), ..dashboard.Activities, ..dashboard.Events
    ];

    [Fact]
    public void show_a_paused_notice_only_while_the_connected_daemon_reports_a_pause()
    {
        var culture = new CultureService("en-GB");
        var connection = Connected();
        var dashboard = new DashboardViewModel(RealLocalisation(culture), culture, () => new NavigationService([.. Enum.GetValues<ScreenId>().Select(id => new FakeScreen(id))]), new FixedSource(Snapshot(SyncHealth.Healthy)), connection, TimeProvider.System);
        var changes = 0;
        dashboard.PropertyChanged += (_, _) => changes++;
        dashboard.IsSyncPaused.ShouldBeFalse();

        connection.SyncStatus = Option.Some(new SyncStatusView(ProviderHealthState.Healthy, 0, 0, null, true));

        changes.ShouldBeGreaterThan(0);
        dashboard.IsSyncPaused.ShouldBeTrue();
        dashboard.PausedNotice.ShouldBe("Sync is paused. Nothing new is synced until syncing resumes.");
        connection.State = ConnectionState.Disconnected;
        dashboard.IsSyncPaused.ShouldBeFalse();
    }

    [Fact]
    public void report_progress_as_a_percentage_of_items_analysed()
    {
        var (dashboard, _) = Create();

        dashboard.ProgressPercent.ShouldBe(100d * 183442 / 702144);
    }

    [Fact]
    public void always_show_attention_required()
    {
        var (dashboard, _) = Create(Snapshot(SyncHealth.Healthy));

        dashboard.ConflictsText.ShouldContain("0");
        dashboard.ErrorsText.ShouldContain("0");
        dashboard.WarningsText.ShouldContain("0");
        dashboard.AttentionHeading.ShouldNotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData(nameof(SyncHealth.Critical), true)]
    [InlineData(nameof(SyncHealth.AttentionRequired), false)]
    [InlineData(nameof(SyncHealth.Healthy), false)]
    [InlineData(nameof(SyncHealth.Unknown), false)]
    public void offer_the_activity_link_beside_the_summary_only_when_sync_has_stopped(string health, bool expected)
        => Create(Snapshot(Enum.Parse<SyncHealth>(health))).Dashboard.IsCritical.ShouldBe(expected);

    [Theory]
    [InlineData(0, "less than a minute")]
    [InlineData(1, "1 minute")]
    [InlineData(59, "59 minutes")]
    [InlineData(60, "1 hour")]
    [InlineData(61, "1 hour 1 minute")]
    [InlineData(192, "3 hours 12 minutes")]
    [InlineData(1439, "23 hours 59 minutes")]
    [InlineData(1440, "1 day")]
    [InlineData(4329, "3 days")]
    [InlineData(4569, "3 days 4 hours")]
    public void show_the_time_left_in_minutes_then_hours_then_days(int minutes, string expected)
        => Create(Snapshot(SyncHealth.Active, remaining: TimeSpan.FromMinutes(minutes))).Dashboard.EstimatedRemainingText.ShouldBe($"Estimated time remaining: {expected}");

    private static DashboardView View(
        TimeSpan? remaining = null,
        DateTimeOffset? reconciled = null,
        int pending = 0,
        int running = 0,
        long analysed = 10,
        long? total = 10,
        IPC.DashboardSetup setup = IPC.DashboardSetup.Ready,
        DateTimeOffset? polled = null,
        DateTimeOffset? changed = null,
        int failed = 0,
        double? rate = null,
        DashboardStage stage = DashboardStage.ExecuteQueue)
        => new(ProviderHealthState.Healthy, stage, reconciled, polled, changed, analysed, total, rate, remaining, [], pending, running, 0, failed, 0, 0, 0, [], [], setup);

    private static DashboardViewModel At(DateTimeOffset now, DashboardView view)
    {
        var clock = new FixedZoneTime(now, TimeSpan.Zero);
        var culture = new CultureService("en-GB", clock);

        return new DashboardViewModel(RealLocalisation(culture), culture, () => new FakeNavigationService(), new FixedSource(DashboardSnapshot.From(view)), Connected(), clock);
    }

    private static string RemainingFor(DashboardView view) => Create(DashboardSnapshot.From(view)).Dashboard.EstimatedRemainingText;

    [Fact]
    public void say_the_time_left_is_being_worked_out_on_first_run()
        => RemainingFor(View(analysed: 0, total: null)).ShouldBe("Working out time remaining…");

    [Theory]
    [InlineData(1, 0, 10)]
    [InlineData(0, 1, 10)]
    [InlineData(0, 0, 9)]
    public void say_the_time_left_is_being_worked_out_while_work_is_outstanding_and_no_rate_is_known(int pending, int running, long analysed)
        => RemainingFor(View(reconciled: Moment, pending: pending, running: running, analysed: analysed)).ShouldBe("Working out time remaining…");

    [Fact]
    public void show_the_time_left_once_the_daemon_sends_an_estimate()
        => RemainingFor(View(remaining: TimeSpan.FromMinutes(17), analysed: 0, total: null)).ShouldBe("Estimated time remaining: 17 minutes");

    [Fact]
    public void collapse_to_an_up_to_date_summary_when_idle()
    {
        var (dashboard, _) = Create(DashboardSnapshot.From(View(reconciled: Moment, analysed: 252703, total: 252703)));

        dashboard.IsIdle.ShouldBeTrue();
        dashboard.IsSyncing.ShouldBeFalse();
        dashboard.UpToDateText.ShouldBe("252,703 items up to date");
    }

    [Fact]
    public void word_a_single_up_to_date_item_in_the_singular()
        => Create(DashboardSnapshot.From(View(reconciled: Moment, analysed: 1, total: 1))).Dashboard.UpToDateText.ShouldBe("1 item up to date");

    [Fact]
    public void stay_idle_while_only_failed_operations_remain()
        => Create(DashboardSnapshot.From(View(reconciled: Moment, failed: 3))).Dashboard.IsIdle.ShouldBeTrue();

    [Theory]
    [InlineData(1, 0, 10, DashboardStage.ExecuteQueue)]
    [InlineData(0, 1, 10, DashboardStage.ExecuteQueue)]
    [InlineData(0, 0, 9, DashboardStage.ExecuteQueue)]
    [InlineData(0, 0, 10, DashboardStage.EnumerateRemoteState)]
    [InlineData(0, 0, 10, DashboardStage.AnalyseChanges)]
    public void show_the_running_view_while_a_folder_is_crawled_or_operations_are_queued(int pending, int running, long analysed, DashboardStage stage)
    {
        var (dashboard, _) = Create(DashboardSnapshot.From(View(reconciled: Moment, pending: pending, running: running, analysed: analysed, stage: stage)));

        dashboard.IsIdle.ShouldBeFalse();
        dashboard.IsSyncing.ShouldBeTrue();
    }

    [Fact]
    public void not_be_idle_before_the_first_sync_check()
        => Create(DashboardSnapshot.From(View())).Dashboard.IsIdle.ShouldBeFalse();

    [Fact]
    public void not_be_idle_while_the_daemon_link_is_down()
    {
        var connection = Connected();
        var culture = new CultureService("en-GB");
        using var dashboard = new DashboardViewModel(RealLocalisation(culture), culture, () => new FakeNavigationService(), new FixedSource(DashboardSnapshot.From(View(reconciled: Moment))), connection, TimeProvider.System);

        connection.State = ConnectionState.Disconnected;

        dashboard.IsIdle.ShouldBeFalse();
    }

    [Fact]
    public void show_the_last_change_synced_only_once_a_change_has_been_synced()
    {
        var (without, _) = Create(DashboardSnapshot.From(View(reconciled: Moment)));
        using var with = At(Moment, View(reconciled: Moment, changed: Moment));

        without.HasLastChangeSynced.ShouldBeFalse();
        with.HasLastChangeSynced.ShouldBeTrue();
        with.LastChangeSyncedText.ShouldBe("Last change synced at 14:32");
    }

    [Fact]
    public void hide_speed_and_time_left_until_the_daemon_has_a_rate()
    {
        var (unknown, _) = Create(DashboardSnapshot.From(View(reconciled: Moment, pending: 5)));
        var (known, _) = Create(DashboardSnapshot.From(View(reconciled: Moment, pending: 5, rate: 2, remaining: TimeSpan.FromMinutes(3))));

        unknown.HasThroughput.ShouldBeFalse();
        unknown.EstimatedRemainingText.ShouldBe("Working out time remaining…");
        known.HasThroughput.ShouldBeTrue();
        known.EstimatedRemainingText.ShouldBe("Estimated time remaining: 3 minutes");
    }

    [Theory]
    [InlineData(0, "less than a minute")]
    [InlineData(2, "2 minutes")]
    [InlineData(90, "1 hour 30 minutes")]
    public void say_how_long_ago_the_newest_check_was(int minutesSincePoll, string expected)
    {
        using var dashboard = At(Moment.AddMinutes(1 + minutesSincePoll), View(reconciled: Moment, polled: Moment.AddMinutes(1)));

        dashboard.LastCheckedText.ShouldBe($"Last checked: {expected} ago");
    }

    [Fact]
    public void say_no_check_has_happened_yet()
    {
        using var dashboard = At(Moment, View());

        dashboard.LastCheckedText.ShouldBe("Last checked: none yet");
    }

    [Fact]
    public void refresh_how_long_ago_the_last_check_was_as_time_passes()
    {
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider(Moment);
        var culture = new CultureService("en-GB", clock);
        using var dashboard = new DashboardViewModel(RealLocalisation(culture), culture, () => new FakeNavigationService(), new FixedSource(DashboardSnapshot.From(View(reconciled: Moment))), Connected(), clock);
        var refreshed = new List<string?>();
        dashboard.PropertyChanged += (_, args) => refreshed.Add(args.PropertyName);

        clock.Advance(DashboardViewModel.LastCheckedRefresh * 2);

        refreshed.ShouldContain(nameof(DashboardViewModel.LastCheckedText));
        dashboard.LastCheckedText.ShouldBe("Last checked: 1 minute ago");
    }

    [Fact]
    public void show_a_throughput_below_one_item_a_second_instead_of_zero()
        => Create(Snapshot(SyncHealth.Active, rate: 0.33)).Dashboard.ThroughputText.ShouldContain("0.3");

    [Fact]
    public void show_an_unknown_rate_and_drop_an_unknown_total()
    {
        var (dashboard, _) = Create(DashboardSnapshot.From(View(analysed: 1, total: null)));

        dashboard.HasThroughput.ShouldBeFalse();
        dashboard.ItemsAnalysedText.ShouldBe("1 item synced");
        dashboard.HasProgress.ShouldBeFalse();
    }

    [Theory]
    [InlineData(0, "Last change synced at 14:32")]
    [InlineData(1, "Last change synced at 21/11/2026 14:32")]
    public void date_a_time_that_is_not_today(int daysLater, string expected)
    {
        using var dashboard = At(Moment.AddDays(daysLater), View(reconciled: Moment, changed: Moment));

        dashboard.LastChangeSyncedText.ShouldBe(expected);
    }

    [Theory]
    [InlineData(ProviderHealthState.Healthy, "OneDrive - Healthy", TrustLevel.Healthy)]
    [InlineData(ProviderHealthState.Degraded, "OneDrive - Sign-in required", TrustLevel.Attention)]
    [InlineData(ProviderHealthState.Unhealthy, "OneDrive - Critical", TrustLevel.Critical)]
    public void word_each_provider_as_the_providers_screen_does(ProviderHealthState health, string text, TrustLevel level)
    {
        var (dashboard, _) = Create(DashboardSnapshot.From(View() with { Providers = [new DashboardProviderView("OneDrive", health)] }));

        var row = dashboard.Providers.ShouldHaveSingleItem();
        (row.Text, row.Level).ShouldBe((text, level));
    }

    [Fact]
    public void never_show_a_bare_synchronising_state()
    {
        var (dashboard, _) = Create(Snapshot(SyncHealth.Active));

        dashboard.ItemsAnalysedText.ShouldContain("183,442");
        dashboard.PhaseText.ShouldNotBeNullOrWhiteSpace();
        dashboard.ThroughputText.ShouldContain("4,232");
        dashboard.EstimatedRemainingText.ShouldContain("17");
        dashboard.Health.Headline.ShouldNotBe("Synchronising");
    }

    [Fact]
    public void list_the_six_pipeline_stages_marking_the_current_one()
    {
        var (dashboard, _) = Create();

        dashboard.Stages.Count.ShouldBe(6);
        dashboard.Stages.Select(stage => stage.State).Distinct().Count().ShouldBe(3);
        dashboard.Stages.Single(stage => stage.IsCurrent).Name.ShouldBe(dashboard.Stages[1].Name);
    }

    [Fact]
    public void show_every_stage_as_done_once_the_queue_has_drained()
    {
        var (dashboard, _) = Create(Snapshot(SyncHealth.Healthy, stage: Option.Some(ReconciliationStage.ExecuteQueue), pending: 0, running: 0));

        dashboard.Stages.Select(stage => stage.State).Distinct().ShouldBe(["Done"]);
    }

    [Fact]
    public void call_the_progress_items_analysed_while_indexing_and_synced_afterwards()
    {
        var (indexing, _) = Create(Snapshot(SyncHealth.Active, stage: Option.Some(ReconciliationStage.EnumerateRemoteState)));
        var (transferring, _) = Create(Snapshot(SyncHealth.Active, stage: Option.Some(ReconciliationStage.ExecuteQueue)));

        indexing.ItemsAnalysedText.ShouldContain("items checked");
        transferring.ItemsAnalysedText.ShouldContain("items synced");
    }

    [Fact]
    public void show_every_stage_as_pending_and_none_as_current_before_any_sync_has_run()
    {
        var (dashboard, _) = Create(Snapshot(SyncHealth.Active, stage: Option.None<ReconciliationStage>()));

        dashboard.Stages.Select(stage => stage.State).Distinct().ShouldBe(["Pending"]);
        dashboard.Stages.ShouldAllBe(stage => !stage.IsCurrent);
        dashboard.PhaseText.ShouldContain("Not started");
    }

    [Theory]
    [InlineData(IPC.DashboardSetup.NoAccount, "No account is connected")]
    [InlineData(IPC.DashboardSetup.NoFolders, "No folders are selected")]
    public void ask_for_setup_instead_of_showing_sync_progress(IPC.DashboardSetup setup, string notice)
    {
        var (dashboard, _) = Create(Snapshot(SyncHealth.SetupRequired, setup: setup));

        dashboard.IsSetupNeeded.ShouldBeTrue();
        dashboard.IsSetupComplete.ShouldBeFalse();
        dashboard.SetupNotice.ShouldContain(notice);
        dashboard.Health.Headline.ShouldBe("SET UP SYNC");
    }

    [Fact]
    public void not_ask_for_setup_once_an_account_and_folders_exist()
    {
        var (dashboard, _) = Create();

        dashboard.IsSetupNeeded.ShouldBeFalse();
        dashboard.IsSetupComplete.ShouldBeTrue();
    }

    [Fact]
    public void open_providers_from_the_setup_notice()
    {
        var (dashboard, navigation) = Create(Snapshot(SyncHealth.SetupRequired, setup: IPC.DashboardSetup.NoAccount));

        dashboard.OpenSetupCommand.Execute(null);

        navigation.Current.Id.ShouldBe(ScreenId.Providers);
    }

    [Fact]
    public void have_no_missing_localisation()
    {
        var (dashboard, _) = Create();

        AllTexts(dashboard).ShouldAllBe(text => !string.IsNullOrWhiteSpace(text) && !text.StartsWith("!", StringComparison.Ordinal));
    }

    [Fact]
    public void deep_link_the_conflict_count_to_conflicts()
    {
        var (dashboard, navigation) = Create();

        dashboard.OpenConflictsCommand.Execute(null);

        navigation.Current.Id.ShouldBe(ScreenId.Conflicts);
    }

    [Fact]
    public void show_the_live_conflict_count_and_follow_it_as_conflicts_come_and_go()
    {
        var culture = new CultureService("en-GB");
        var navigation = new NavigationService([new FakeScreen(ScreenId.Dashboard)]);
        var connection = Connected();
        var dashboard = new DashboardViewModel(RealLocalisation(culture), culture, () => navigation, new FixedSource(Snapshot(SyncHealth.Active, conflicts: 7)), connection, TimeProvider.System);
        var changed = new List<string?>();
        dashboard.PropertyChanged += (_, args) => changed.Add(args.PropertyName);
        dashboard.ConflictsText.ShouldBe("Conflicts: 0");

        var conflict = new IPC.ConflictView(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "ModifyModify", Moment, "Open", "a.txt", null, null);
        var deferred = conflict with { ConflictId = Guid.NewGuid(), Status = "Deferred" };
        connection.ReplaceConflicts(ConflictPages.Of(conflict, deferred));

        dashboard.ConflictsText.ShouldBe("Conflicts: 2");
        changed.ShouldContain(nameof(DashboardViewModel.ConflictsText));

        connection.ReplaceConflicts(ConflictPages.Of(deferred));

        dashboard.ConflictsText.ShouldBe("Conflicts: 1");
    }

    [Fact]
    public void word_the_conflicts_link_as_review_conflicts()
    {
        var (dashboard, _) = Create();

        dashboard.OpenConflictsText.ShouldBe("Review conflicts");
    }

    [Fact]
    public void deep_link_the_queue_providers_and_recent_events()
    {
        var (dashboard, navigation) = Create();
        var cases = new (System.Windows.Input.ICommand Command, ScreenId Expected)[]
        {
            (dashboard.OpenQueueCommand, ScreenId.Queue),
            (dashboard.OpenProvidersCommand, ScreenId.Providers),
            (dashboard.OpenActivityCommand, ScreenId.Activity)
        };

        foreach (var (command, expected) in cases)
        {
            command.Execute(null);
            navigation.Current.Id.ShouldBe(expected);
        }
    }

    [Fact]
    public void show_the_snapshot_from_the_daemon()
    {
        var (dashboard, _) = Create();

        dashboard.IsDisconnected.ShouldBeFalse();
        dashboard.ItemsAnalysedText.ShouldContain("183,442");
        dashboard.Providers.Select(provider => provider.Text).ShouldBe(["OneDrive - Healthy"]);
    }

    [Fact]
    public async Task apply_pushed_changes()
    {
        var client = new FakeIpcClient([], available: true);
        var connection = new ConnectionViewModel(() => client, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        var culture = new CultureService("en-GB");
        using var dashboard = new DashboardViewModel(RealLocalisation(culture), culture, () => new NavigationService([new FakeScreen(ScreenId.Dashboard)]), new FixedSource(Snapshot(SyncHealth.Active)), connection, TimeProvider.System);
        using var source = new CancellationTokenSource();
        var run = connection.RunAsync(source.Token);
        await WaitForAsync(() => connection.State == ConnectionState.Connected);

        client.Raise(new DashboardChanged(new DashboardView(ProviderHealthState.Healthy, DashboardStage.ExecuteQueue, null, null, null, 5, 10, null, null, [], 3, 0, 0, 0, 0, 0, 0, [new DashboardOperationView("DownloadFile", "a.txt")], ["QueueDrained"], IPC.DashboardSetup.Ready)));

        dashboard.PendingText.ShouldBe("Pending: 3");
        dashboard.ItemsAnalysedText.ShouldContain("5 / 10");
        dashboard.Activities.ShouldBe(["Download: a.txt"]);
        dashboard.Events.ShouldBe(["Queued sync jobs completed"]);
        await source.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(() => run);
    }

    [Fact]
    public void show_disconnected_when_the_daemon_link_is_down()
    {
        var culture = new CultureService("en-GB");
        var connection = Connected();
        using var dashboard = new DashboardViewModel(RealLocalisation(culture), culture, () => new NavigationService([new FakeScreen(ScreenId.Dashboard)]), new FixedSource(Snapshot(SyncHealth.Active)), connection, TimeProvider.System);
        dashboard.IsDisconnected.ShouldBeFalse();

        connection.State = ConnectionState.Disconnected;

        dashboard.IsDisconnected.ShouldBeTrue();
        dashboard.Health.Headline.ShouldBe("STATUS UNKNOWN");
        dashboard.Health.Summary.ShouldBe("The background sync service is not connected, so the state of sync is not known.");
        dashboard.Health.Indicator.Level.ShouldBe(TrustLevel.Unknown);
        dashboard.IsCritical.ShouldBeFalse();
        dashboard.ItemsAnalysedText.ShouldBe("unknown / unknown items synced");
        dashboard.HasProgress.ShouldBeFalse();
        dashboard.HasThroughput.ShouldBeFalse();
        dashboard.EstimatedRemainingText.ShouldBe("Estimated time remaining: unknown");
        dashboard.LastCheckedText.ShouldBe("Last checked: unknown");
        new[] { dashboard.PendingText, dashboard.RunningText, dashboard.CompletedText, dashboard.FailedText, dashboard.ConflictsText, dashboard.ErrorsText, dashboard.WarningsText }
            .ShouldBe(["Pending: unknown", "Running: unknown", "Completed: unknown", "Failed: unknown", "Conflicts: unknown", "Errors: unknown", "Warnings: unknown"]);
        dashboard.Providers.ShouldBeEmpty();
        dashboard.Activities.ShouldBeEmpty();
        dashboard.Events.ShouldBeEmpty();
        dashboard.Stages.Select(stage => stage.State).ShouldAllBe(state => state == "Pending");
        dashboard.DisconnectedNotice.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void show_the_daemon_values_again_after_a_reconnect()
    {
        var culture = new CultureService("en-GB");
        var connection = Connected();
        using var dashboard = new DashboardViewModel(RealLocalisation(culture), culture, () => new NavigationService([new FakeScreen(ScreenId.Dashboard)]), new FixedSource(Snapshot(SyncHealth.Critical, errors: 2)), connection, TimeProvider.System);
        connection.State = ConnectionState.Disconnected;

        connection.State = ConnectionState.Connected;

        dashboard.IsDisconnected.ShouldBeFalse();
        dashboard.Health.Headline.ShouldBe("SYNC HAS STOPPED");
        dashboard.IsCritical.ShouldBeTrue();
        dashboard.ItemsAnalysedText.ShouldBe("183,442 / 702,144 items checked");
        dashboard.PendingText.ShouldBe("Pending: 1,245");
        dashboard.ErrorsText.ShouldBe("Errors: 2");
        dashboard.ConflictsText.ShouldBe("Conflicts: 0");
        dashboard.EstimatedRemainingText.ShouldBe("Estimated time remaining: 17 minutes");
    }

    [Fact]
    public void show_each_accounts_running_count_against_its_limit_beside_the_total_and_follow_the_queue()
    {
        var culture = new CultureService("en-GB");
        var connection = Connected();
        using var dashboard = new DashboardViewModel(RealLocalisation(culture), culture, () => new NavigationService([new FakeScreen(ScreenId.Dashboard)]), new FixedSource(Snapshot(SyncHealth.Active)), connection, TimeProvider.System);
        var work = Guid.NewGuid();
        var home = Guid.NewGuid();
        connection.Queue = new QueueView(0, 2, 0, 0, [], [new AccountRunningView(work, "work@example.com", 2, 2), new AccountRunningView(home, "home@example.com", 0, 4)]);
        var changed = new List<string?>();
        dashboard.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        connection.Queue = new QueueView(0, 2, 0, 0, [], [new AccountRunningView(work, "work@example.com", 1, 2), new AccountRunningView(home, "home@example.com", 1, 4)]);

        changed.ShouldContain(nameof(DashboardViewModel.AccountsRunning));
        dashboard.AccountsRunning.ShouldBe(["work@example.com: 1 / 2 running", "home@example.com: 1 / 4 running"]);
        dashboard.RunningText.ShouldBe("Running: 8");
    }

    [Fact]
    public void show_no_account_running_counts_while_the_daemon_link_is_down()
    {
        var culture = new CultureService("en-GB");
        var connection = Connected();
        using var dashboard = new DashboardViewModel(RealLocalisation(culture), culture, () => new NavigationService([new FakeScreen(ScreenId.Dashboard)]), new FixedSource(Snapshot(SyncHealth.Active)), connection, TimeProvider.System);
        connection.Queue = new QueueView(0, 1, 0, 0, [], [new AccountRunningView(Guid.NewGuid(), "work@example.com", 1, 2)]);

        connection.State = ConnectionState.Disconnected;

        dashboard.AccountsRunning.ShouldBeEmpty();
    }

    [Fact]
    public async Task honour_cancellation_when_refreshing()
    {
        var culture = new CultureService("en-GB");
        using var dashboard = new DashboardViewModel(
            RealLocalisation(culture),
            culture,
            () => new NavigationService([new FakeScreen(ScreenId.Dashboard)]),
            new IpcDashboardSource(() => new FakeIpcClient([], available: true)),
            new ConnectionViewModel(() => new FakeIpcClient([], available: false), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1)), TimeProvider.System);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => dashboard.RefreshAsync(cancelled.Token));
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition() && DateTime.UtcNow < deadline) await Task.Delay(10, TestContext.Current.CancellationToken);
        condition().ShouldBeTrue();
    }
}
