using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Application;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.CloudSync.Presentation.Notifications;
using AStarDev.CloudSync.Presentation.Providers;
using AStarDev.CloudSync.Presentation.Settings;
using AStarDev.CloudSync.Presentation.SyncScopes;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Presentation.TestsUnit.Settings;

public sealed class SettingsViewModelShould
{
    private static LocalisationService RealLocalisation()
        => new(new CultureService("en-GB"), LocalisationCatalogue.LoadAll(typeof(LocalisationCatalogue).Assembly).ShouldBeOfType<Ok<IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>, LocalisationError>>().Value, "en-GB");

    private static (SettingsViewModel Settings, FakeNavigationService Navigation) Create() => Create(new FakeIpcClient([], available: true), new FakeThemeService(), new FakeNotificationService());

    private static (SettingsViewModel Settings, FakeNavigationService Navigation) Create(FakeIpcClient client, FakeThemeService theme, FakeNotificationService notifications) => Create(client, theme, notifications, RealLocalisation());

    private static (SettingsViewModel Settings, FakeNavigationService Navigation) Create(FakeIpcClient client, FakeThemeService theme, FakeNotificationService notifications, LocalisationService localisation)
    {
        var selection = new ScopeSelectionViewModel(() => client, new FakeFolderPicker(null));
        var navigation = new FakeNavigationService();

        return (new SettingsViewModel(localisation, () => navigation, TestAccountSetup.For(() => client, selection, new AccountsViewModel(() => client)), () => client, theme, () => notifications), navigation);
    }

    private static readonly Guid OtherAccount = new("22222222-2222-2222-2222-222222222222");

    private static FakeIpcClient TwoAccounts() => new([], available: true)
    {
        AccountsReply = new Ok<AccountsView, IpcError>(new AccountsView([new AccountView(FakeIpcClient.KnownAccount, "First", "OneDrive", AccountState.Connected), new AccountView(OtherAccount, "Second", "OneDrive", AccountState.Connected, 6)])),
        JobsReply = new Ok<SyncJobsView, IpcError>(new SyncJobsView([new SyncJobView(Guid.NewGuid(), FakeIpcClient.KnownAccount, "First", "/home/first", SyncBootstrapMode.Merge), new SyncJobView(Guid.NewGuid(), OtherAccount, "Second", "/home/second", SyncBootstrapMode.Download)]))
    };

    private static async Task<SettingsViewModel> OpenedForAsync(FakeIpcClient client, string? targetId)
    {
        var selection = new ScopeSelectionViewModel(() => client, new FakeFolderPicker(null));
        var accounts = new AccountsViewModel(() => client);
        await accounts.RefreshAsync(TestContext.Current.CancellationToken);
        var navigation = new FakeNavigationService();
        var settings = new SettingsViewModel(RealLocalisation(), () => navigation, TestAccountSetup.For(() => client, selection, accounts), () => client, new FakeThemeService(), () => new FakeNotificationService());
        settings.OnNavigatedTo(targetId);
        await (selection.RefreshCommand.ExecutionTask ?? Task.CompletedTask);

        return settings;
    }

    [Fact]
    public async Task show_the_job_of_the_account_it_was_opened_for()
    {
        var settings = await OpenedForAsync(TwoAccounts(), OtherAccount.ToString());

        settings.Selection.AccountId.ShouldBe(OtherAccount);
        settings.Selection.LocalRoot.ShouldBe("/home/second");
        settings.Selection.BootstrapMode.ShouldBe(SyncBootstrapMode.Download);
    }

    [Fact]
    public async Task open_the_synchronisation_section_when_opened_for_an_account()
    {
        var settings = await OpenedForAsync(TwoAccounts(), OtherAccount.ToString());

        settings.IsSynchronisation.ShouldBeTrue();
    }

    [Fact]
    public async Task name_the_account_it_was_opened_for()
    {
        var settings = await OpenedForAsync(TwoAccounts(), OtherAccount.ToString());

        settings.AccountName.ShouldBe("Second");
    }

    [Fact]
    public async Task keep_the_chosen_account_when_opened_again_without_one()
    {
        var settings = await OpenedForAsync(TwoAccounts(), OtherAccount.ToString());

        settings.OnNavigatedTo(null);
        await (settings.Selection.RefreshCommand.ExecutionTask ?? Task.CompletedTask);

        settings.Selection.AccountId.ShouldBe(OtherAccount);
        settings.Selection.LocalRoot.ShouldBe("/home/second");
    }

    [Fact]
    public async Task show_the_concurrency_of_the_account_it_was_opened_for()
    {
        var settings = await OpenedForAsync(TwoAccounts(), OtherAccount.ToString());

        settings.MaxConcurrentOperations.ShouldBe(6);
        settings.ConcurrencyPosition.ShouldBe(3);
    }

    [Fact]
    public async Task send_nothing_when_only_showing_the_concurrency()
    {
        var client = TwoAccounts();

        await OpenedForAsync(client, OtherAccount.ToString());

        client.Sent.OfType<SetAccountConcurrency>().ShouldBeEmpty();
    }

    [Fact]
    public async Task send_the_new_concurrency_of_the_account_when_the_slider_moves()
    {
        var client = TwoAccounts();
        var settings = await OpenedForAsync(client, OtherAccount.ToString());

        settings.ConcurrencyPosition = 4;
        await (settings.SendConcurrencyCommand.ExecutionTask ?? Task.CompletedTask);

        client.Sent.OfType<SetAccountConcurrency>().ShouldBe([new SetAccountConcurrency(OtherAccount, 8)]);
        settings.ErrorMessage.ShouldBeNull();
    }

    [Theory]
    [InlineData(-1, 1)]
    [InlineData(1.4, 2)]
    [InlineData(2.6, 6)]
    [InlineData(9, 8)]
    public async Task snap_the_slider_to_an_allowed_concurrency(double position, int expected)
    {
        var settings = await OpenedForAsync(new FakeIpcClient([], available: true), null);

        settings.ConcurrencyPosition = position;

        settings.MaxConcurrentOperations.ShouldBe(expected);
    }

    [Fact]
    public async Task go_back_to_the_stored_concurrency_when_the_daemon_refuses_it()
    {
        var client = TwoAccounts();
        var settings = await OpenedForAsync(client, OtherAccount.ToString());
        client.CommandReply = new Ok<CommandResult, IpcError>(new CommandResult(CommandOutcome.Rejected, "not allowed"));

        settings.ConcurrencyPosition = 0;
        await (settings.SendConcurrencyCommand.ExecutionTask ?? Task.CompletedTask);

        settings.ErrorMessage.ShouldBe("not allowed");
        settings.MaxConcurrentOperations.ShouldBe(6);
    }

    [Fact]
    public async Task honour_cancellation_when_sending_the_concurrency()
    {
        var settings = await OpenedForAsync(TwoAccounts(), OtherAccount.ToString());
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => settings.SendConcurrencyAsync(cancelled.Token));
    }

    [Fact]
    public async Task show_the_first_account_when_opened_without_one_and_none_was_chosen()
    {
        var settings = await OpenedForAsync(TwoAccounts(), null);

        settings.Selection.AccountId.ShouldBe(FakeIpcClient.KnownAccount);
        settings.AccountName.ShouldBe("First");
    }

    private static FakeIpcClient WithSettings(params (string Name, string Value)[] values) => new([], available: true) { SettingsReply = new Ok<SettingsView, IpcError>(new SettingsView(values.ToDictionary(value => value.Name, value => value.Value))) };

    [Fact]
    public void ask_for_confirmation_before_stopping_the_daemon_and_send_nothing_yet()
    {
        var client = new FakeIpcClient([], available: true);
        var (settings, _) = Create(client, new FakeThemeService(), new FakeNotificationService());

        settings.RequestStopDaemonCommand.Execute(null);

        settings.IsDaemonConfirmationShown.ShouldBeTrue();
        settings.DaemonConfirmationText.ShouldContain("Stop");
        client.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task stop_the_daemon_once_confirmed()
    {
        var client = new FakeIpcClient([], available: true);
        var (settings, _) = Create(client, new FakeThemeService(), new FakeNotificationService());
        settings.RequestStopDaemonCommand.Execute(null);

        await settings.ConfirmDaemonRequestAsync(TestContext.Current.CancellationToken);

        client.Sent.ShouldBe([new StopDaemon(false)]);
        settings.IsDaemonConfirmationShown.ShouldBeFalse();
        settings.ErrorMessage.ShouldBeNull();
    }

    [Fact]
    public async Task restart_the_daemon_once_confirmed()
    {
        var client = new FakeIpcClient([], available: true);
        var (settings, _) = Create(client, new FakeThemeService(), new FakeNotificationService());
        settings.RequestRestartDaemonCommand.Execute(null);

        await settings.ConfirmDaemonRequestAsync(TestContext.Current.CancellationToken);

        client.Sent.ShouldBe([new StopDaemon(true)]);
    }

    [Fact]
    public void send_nothing_when_the_daemon_request_is_cancelled()
    {
        var client = new FakeIpcClient([], available: true);
        var (settings, _) = Create(client, new FakeThemeService(), new FakeNotificationService());
        settings.RequestRestartDaemonCommand.Execute(null);

        settings.CancelDaemonRequestCommand.Execute(null);

        settings.IsDaemonConfirmationShown.ShouldBeFalse();
        client.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task show_why_the_daemon_declined_to_stop()
    {
        var client = new FakeIpcClient([], available: true) { CommandReply = new Ok<CommandResult, IpcError>(new CommandResult(CommandOutcome.Rejected, "Busy.")) };
        var (settings, _) = Create(client, new FakeThemeService(), new FakeNotificationService());
        settings.RequestStopDaemonCommand.Execute(null);

        await settings.ConfirmDaemonRequestAsync(TestContext.Current.CancellationToken);

        settings.ErrorMessage.ShouldBe("Busy.");
    }

    [Fact]
    public async Task load_the_values_from_the_daemon()
    {
        var client = WithSettings((SettingKeys.Theme, "Light"), (SettingKeys.NotifyOnConflict, "false"), (SettingKeys.NotifyOnError, "true"), (SettingKeys.NotifyOnCompletion, "true"), (SettingKeys.AuditRetentionDays, "30"), (SettingKeys.TelemetryRetentionDays, "3"));
        var (settings, _) = Create(client, new FakeThemeService(), new FakeNotificationService());

        await settings.LoadAsync(TestContext.Current.CancellationToken);

        settings.Theme.ShouldBe("Light");
        settings.NotifyOnConflict.ShouldBeFalse();
        settings.NotifyOnError.ShouldBeTrue();
        settings.NotifyOnCompletion.ShouldBeTrue();
        settings.AuditRetentionDays.ShouldBe(30);
        settings.TelemetryRetentionDays.ShouldBe(3);
        settings.ErrorMessage.ShouldBeNull();
    }

    [Fact]
    public async Task apply_the_loaded_theme_and_notification_preferences()
    {
        var theme = new FakeThemeService();
        var notifications = new FakeNotificationService();
        var (settings, _) = Create(WithSettings((SettingKeys.Theme, "Light"), (SettingKeys.NotifyOnCompletion, "true"), (SettingKeys.NotifyOnConflict, "false"), (SettingKeys.NotifyOnError, "true")), theme, notifications);

        await settings.LoadAsync(TestContext.Current.CancellationToken);

        theme.Current.ShouldBe("Light");
        notifications.Preferences.ShouldBeEquivalentTo(new NotificationPreferences(false, true, true, new HashSet<Guid>()));
    }

    [Fact]
    public async Task keep_the_defaults_and_report_when_the_daemon_is_unreachable()
    {
        var (settings, _) = Create(new FakeIpcClient([], available: false), new FakeThemeService(), new FakeNotificationService());

        await settings.LoadAsync(TestContext.Current.CancellationToken);

        settings.ErrorMessage.ShouldBe(PresentationConstants.DaemonUnreachableText);
        settings.Theme.ShouldBe("Dark");
    }

    [Fact]
    public void offer_every_language_with_texts_named_in_its_own_language()
    {
        var (settings, _) = Create();

        settings.Languages.ShouldContain(new LanguageChoice("en-GB", "English (United Kingdom)"));
        settings.Languages.ShouldContain(new LanguageChoice("es-ES", "español (España)"));
        settings.Language.Code.ShouldBe("en-GB");
    }

    [Fact]
    public async Task apply_the_loaded_language()
    {
        var localisation = RealLocalisation();
        var (settings, _) = Create(WithSettings((SettingKeys.Language, "es-ES")), new FakeThemeService(), new FakeNotificationService(), localisation);

        await settings.LoadAsync(TestContext.Current.CancellationToken);

        settings.Language.Code.ShouldBe("es-ES");
        localisation.Language.ShouldBe("es-ES");
    }

    [Fact]
    public async Task show_the_default_language_for_a_loaded_language_without_texts()
    {
        var localisation = RealLocalisation();
        var (settings, _) = Create(WithSettings((SettingKeys.Language, "fr-FR")), new FakeThemeService(), new FakeNotificationService(), localisation);

        await settings.LoadAsync(TestContext.Current.CancellationToken);

        settings.Language.Code.ShouldBe("en-GB");
        localisation.Language.ShouldBe("en-GB");
    }

    [Fact]
    public async Task save_and_apply_a_changed_language()
    {
        var client = WithSettings((SettingKeys.Language, "en-GB"));
        var localisation = RealLocalisation();
        var (settings, _) = Create(client, new FakeThemeService(), new FakeNotificationService(), localisation);
        await settings.LoadAsync(TestContext.Current.CancellationToken);

        settings.Language = settings.Languages.Single(choice => choice.Code == "es-ES");
        await settings.SaveAsync(TestContext.Current.CancellationToken);

        client.Sent.ShouldBe([new SetSetting(SettingKeys.Language, "es-ES")]);
        localisation.Language.ShouldBe("es-ES");
    }

    [Fact]
    public void keep_the_shown_section_when_the_texts_are_refreshed()
    {
        var (settings, _) = Create();
        settings.SelectedCategory = settings.Categories.Single(category => category.Category == SettingsCategory.Notifications);

        settings.RefreshTexts();

        settings.SelectedCategory.Category.ShouldBe(SettingsCategory.Notifications);
        settings.IsNotifications.ShouldBeTrue();
    }

    [Fact]
    public async Task save_a_changed_theme()
    {
        var client = WithSettings((SettingKeys.Theme, "Dark"));
        var theme = new FakeThemeService();
        var (settings, _) = Create(client, theme, new FakeNotificationService());
        await settings.LoadAsync(TestContext.Current.CancellationToken);

        settings.Theme = "Light";
        await settings.SaveAsync(TestContext.Current.CancellationToken);

        client.Sent.ShouldBe([new SetSetting(SettingKeys.Theme, "Light")]);
        theme.Current.ShouldBe("Light");
        settings.ErrorMessage.ShouldBeNull();
    }

    [Fact]
    public async Task apply_notification_preferences()
    {
        var client = WithSettings();
        var notifications = new FakeNotificationService();
        var (settings, _) = Create(client, new FakeThemeService(), notifications);
        await settings.LoadAsync(TestContext.Current.CancellationToken);

        settings.NotifyOnCompletion = true;
        settings.NotifyOnConflict = false;
        await settings.SaveAsync(TestContext.Current.CancellationToken);

        notifications.Preferences.ShouldBeEquivalentTo(new NotificationPreferences(false, true, true, new HashSet<Guid>()));
        client.Sent.ShouldBe([new SetSetting(SettingKeys.NotifyOnConflict, "false"), new SetSetting(SettingKeys.NotifyOnCompletion, "true")]);
    }

    [Fact]
    public async Task list_every_account_with_its_folder_scanned_switch_from_the_saved_mute_list()
    {
        var client = TwoAccounts();
        client.SettingsReply = new Ok<SettingsView, IpcError>(new SettingsView(new Dictionary<string, string> { [SettingKeys.FolderScannedMutedAccounts] = OtherAccount.ToString() }));
        var settings = await OpenedForAsync(client, null);

        await settings.LoadAsync(TestContext.Current.CancellationToken);

        settings.FolderScannedAccounts.Select(row => (row.Name, row.IsEnabled)).ShouldBe([("First", true), ("Second", false)]);
    }

    [Fact]
    public async Task save_and_apply_a_folder_scanned_switch_turned_off()
    {
        var client = TwoAccounts();
        client.SettingsReply = new Ok<SettingsView, IpcError>(new SettingsView(new Dictionary<string, string> { [SettingKeys.FolderScannedMutedAccounts] = string.Empty }));
        var notifications = new FakeNotificationService();
        var selection = new ScopeSelectionViewModel(() => client, new FakeFolderPicker(null));
        var accounts = new AccountsViewModel(() => client);
        await accounts.RefreshAsync(TestContext.Current.CancellationToken);
        var settings = new SettingsViewModel(RealLocalisation(), () => new FakeNavigationService(), TestAccountSetup.For(() => client, selection, accounts), () => client, new FakeThemeService(), () => notifications);
        await settings.LoadAsync(TestContext.Current.CancellationToken);

        settings.FolderScannedAccounts.Single(row => row.Name == "Second").IsEnabled = false;
        await settings.SaveAsync(TestContext.Current.CancellationToken);

        client.Sent.ShouldBe([new SetSetting(SettingKeys.FolderScannedMutedAccounts, OtherAccount.ToString())]);
        notifications.Preferences.FolderScannedMuted.ShouldBe([OtherAccount]);
    }

    [Fact]
    public async Task send_changed_retention_to_the_daemon()
    {
        var client = WithSettings();
        var (settings, _) = Create(client, new FakeThemeService(), new FakeNotificationService());
        await settings.LoadAsync(TestContext.Current.CancellationToken);

        settings.AuditRetentionDays = 14;
        settings.TelemetryRetentionDays = 2;
        await settings.SaveAsync(TestContext.Current.CancellationToken);

        client.Sent.ShouldBe([new SetSetting(SettingKeys.AuditRetentionDays, "14"), new SetSetting(SettingKeys.TelemetryRetentionDays, "2")]);
    }

    [Fact]
    public async Task show_the_daemon_message_and_apply_nothing_when_a_value_is_rejected()
    {
        var client = WithSettings();
        client.CommandReply = new Ok<CommandResult, IpcError>(new CommandResult(CommandOutcome.Rejected, "Retention must be at least 1 day."));
        var theme = new FakeThemeService();
        var (settings, _) = Create(client, theme, new FakeNotificationService());
        await settings.LoadAsync(TestContext.Current.CancellationToken);

        settings.AuditRetentionDays = 0;
        settings.Theme = "Light";
        await settings.SaveAsync(TestContext.Current.CancellationToken);

        settings.ErrorMessage.ShouldBe("Retention must be at least 1 day.");
        theme.Current.ShouldBe("Dark");
    }

    [Fact]
    public async Task load_the_extra_operations_from_the_daemon()
    {
        var (settings, _) = Create(WithSettings((SettingKeys.ExtraParallelOperations, "6")), new FakeThemeService(), new FakeNotificationService());

        await settings.LoadAsync(TestContext.Current.CancellationToken);

        settings.ExtraParallelOperations.ShouldBe(6);
        settings.ExtraOperationsPosition.ShouldBe(4);
        settings.ExtraOperationsText.ShouldBe("6 extra");
    }

    [Fact]
    public async Task send_nothing_when_only_loading_the_extra_operations()
    {
        var client = WithSettings((SettingKeys.ExtraParallelOperations, "6"));
        var (settings, _) = Create(client, new FakeThemeService(), new FakeNotificationService());

        await settings.LoadAsync(TestContext.Current.CancellationToken);

        client.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task send_the_new_extra_operations_when_the_slider_moves()
    {
        var client = WithSettings((SettingKeys.ExtraParallelOperations, "4"));
        var (settings, _) = Create(client, new FakeThemeService(), new FakeNotificationService());
        await settings.LoadAsync(TestContext.Current.CancellationToken);

        settings.ExtraOperationsPosition = 0;
        await (settings.SendExtraOperationsCommand.ExecutionTask ?? Task.CompletedTask);

        client.Sent.ShouldBe([new SetSetting(SettingKeys.ExtraParallelOperations, "0")]);
        settings.ErrorMessage.ShouldBeNull();
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(1.4, 1)]
    [InlineData(2.6, 4)]
    [InlineData(9, 8)]
    public void snap_the_slider_to_an_allowed_number_of_extra_operations(double position, int expected)
    {
        var (settings, _) = Create();

        settings.ExtraOperationsPosition = position;

        settings.ExtraParallelOperations.ShouldBe(expected);
    }

    [Fact]
    public async Task go_back_to_the_stored_extra_operations_and_show_why_when_the_daemon_refuses_them()
    {
        var client = WithSettings((SettingKeys.ExtraParallelOperations, "6"));
        var (settings, _) = Create(client, new FakeThemeService(), new FakeNotificationService());
        await settings.LoadAsync(TestContext.Current.CancellationToken);
        client.CommandReply = new Ok<CommandResult, IpcError>(new CommandResult(CommandOutcome.Rejected, "not allowed"));

        settings.ExtraOperationsPosition = 1;
        await (settings.SendExtraOperationsCommand.ExecutionTask ?? Task.CompletedTask);

        settings.ErrorMessage.ShouldBe("not allowed");
        settings.ExtraParallelOperations.ShouldBe(6);
    }

    [Fact]
    public async Task honour_cancellation_when_sending_the_extra_operations()
    {
        var (settings, _) = Create();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => settings.SendExtraOperationsAsync(cancelled.Token));
    }

    [Theory]
    [InlineData("0", true)]
    [InlineData("1", false)]
    [InlineData("4", false)]
    public async Task say_account_limits_above_one_have_no_effect_only_when_there_are_no_extra_operations(string extra, bool shown)
    {
        var (settings, _) = Create(WithSettings((SettingKeys.ExtraParallelOperations, extra)), new FakeThemeService(), new FakeNotificationService());

        await settings.LoadAsync(TestContext.Current.CancellationToken);

        settings.AreAccountLimitsIgnored.ShouldBe(shown);
        settings.AccountLimitsIgnoredText.ShouldBe("With no extra operations, each account runs one operation at a time. Account limits above 1 have no effect until you allow extra operations.");
    }

    [Fact]
    public Task cancel_a_save()
    {
        var (settings, _) = Create();
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        return Should.ThrowAsync<OperationCanceledException>(() => settings.SaveAsync(cancelled.Token));
    }

    [Fact]
    public Task cancel_a_load()
    {
        var (settings, _) = Create();
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        return Should.ThrowAsync<OperationCanceledException>(() => settings.LoadAsync(cancelled.Token));
    }

    [Fact]
    public void expose_the_six_categories()
    {
        var (settings, _) = Create();

        settings.Categories.Select(category => category.Category).ShouldBe([SettingsCategory.General, SettingsCategory.Providers, SettingsCategory.Synchronisation, SettingsCategory.Appearance, SettingsCategory.Notifications, SettingsCategory.Advanced]);
        foreach (var category in settings.Categories) category.Title.ShouldNotStartWith("!");
    }

    [Fact]
    public void start_on_general_and_show_only_the_selected_category()
    {
        var (settings, _) = Create();

        settings.SelectedCategory.Category.ShouldBe(SettingsCategory.General);
        settings.IsGeneral.ShouldBeTrue();
        settings.IsSynchronisation.ShouldBeFalse();

        settings.SelectedCategory = settings.Categories.Single(category => category.Category == SettingsCategory.Synchronisation);

        settings.IsGeneral.ShouldBeFalse();
        settings.IsSynchronisation.ShouldBeTrue();
    }

    [Fact]
    public void open_the_providers_screen_from_the_providers_category()
    {
        var (settings, navigation) = Create();

        settings.OpenProvidersCommand.Execute(null);

        navigation.Visited.ShouldBe([ScreenId.Providers]);
    }

    [Fact]
    public void open_an_advanced_screen()
    {
        var (settings, navigation) = Create();

        settings.OpenAdvancedCommand.Execute(ScreenId.Logs);

        navigation.Visited.ShouldBe([ScreenId.Logs]);
    }

    private static FakeIpcClient HeldSettings(bool answerDespiteCancellation) => new([], available: true)
    {
        HoldQuery = new TaskCompletionSource(),
        AnswerHeldQueryDespiteCancellation = answerDespiteCancellation,
        SettingsReply = new Ok<SettingsView, IpcError>(new SettingsView(new Dictionary<string, string> { [SettingKeys.Theme] = "Light" }))
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task apply_nothing_from_a_load_still_in_flight_when_the_ui_is_disposed(bool answerDespiteCancellation)
    {
        var client = HeldSettings(answerDespiteCancellation);
        var host = OperationScreensHost.Create(client);
        var settings = host.Screen<SettingsViewModel>();
        var load = settings.LoadCommand.ExecuteAsync(null);

        host.Dispose();
        client.HoldQuery!.SetResult();
        await load;

        settings.Theme.ShouldBe("Dark");
        settings.ErrorMessage.ShouldBeNull();
    }

    [Fact]
    public async Task let_a_load_still_in_flight_end_quietly_when_another_one_starts()
    {
        var client = HeldSettings(answerDespiteCancellation: false);
        var settings = OperationScreensHost.Create(client).Screen<SettingsViewModel>();

        var first = settings.LoadCommand.ExecuteAsync(null);
        var second = settings.LoadCommand.ExecuteAsync(null);
        client.HoldQuery!.SetResult();
        await Task.WhenAll(first, second).WaitAsync(TestContext.Current.CancellationToken);

        settings.Theme.ShouldBe("Light");
        settings.ErrorMessage.ShouldBeNull();
    }

    [Fact]
    public async Task load_nothing_once_the_ui_is_disposed()
    {
        var calls = new List<string>();
        var client = new FakeIpcClient(calls, available: true);
        var host = OperationScreensHost.Create(client);
        var settings = host.Screen<SettingsViewModel>();
        host.Dispose();

        await settings.LoadCommand.ExecuteAsync(null);

        calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task ask_for_the_notification_service_before_waiting_on_the_daemon()
    {
        var client = HeldSettings(answerDespiteCancellation: false);
        var released = false;
        var selection = new ScopeSelectionViewModel(() => client, new FakeFolderPicker(null));
        var settings = new SettingsViewModel(
            RealLocalisation(),
            () => new FakeNavigationService(),
            TestAccountSetup.For(() => client, selection, new AccountsViewModel(() => client)),
            () => client,
            new FakeThemeService(),
            () => released ? throw new ObjectDisposedException(nameof(IServiceProvider)) : new FakeNotificationService());
        var load = settings.LoadAsync(TestContext.Current.CancellationToken);

        released = true;
        client.HoldQuery!.SetResult();

        await Should.NotThrowAsync(() => load);
    }

    [Fact]
    public async Task surface_a_cancellation_the_caller_asked_for()
    {
        var client = HeldSettings(answerDespiteCancellation: false);
        var (settings, _) = Create(client, new FakeThemeService(), new FakeNotificationService());
        using var cancellation = new CancellationTokenSource();
        var load = settings.LoadAsync(cancellation.Token);

        await cancellation.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => load);
    }
}
