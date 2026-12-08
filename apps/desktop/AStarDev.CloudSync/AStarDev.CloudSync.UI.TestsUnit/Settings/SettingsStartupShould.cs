using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.UI.Providers;
using AStarDev.CloudSync.UI.Settings;
using AStarDev.CloudSync.UI.SyncScopes;
using AStarDev.CloudSync.UI.TestsUnit.Notifications;
using AStarDev.CloudSync.UI.TestsUnit.TestSupport;
using AStarDev.CloudSync.UI.TestsUnit.Theming;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.UI.TestsUnit.Settings;

public sealed class SettingsStartupShould
{
    private static LocalisationService RealLocalisation()
    {
        var strings = LocalisationCatalogue.Load(typeof(LocalisationCatalogue).Assembly, "en-GB").ShouldBeOfType<Ok<IReadOnlyDictionary<string, string>, LocalisationError>>().Value;

        return new LocalisationService(new CultureService("en-GB"), new Dictionary<string, IReadOnlyDictionary<string, string>> { ["en-GB"] = strings }, "en-GB");
    }

    [Fact]
    public void apply_the_saved_settings_once_the_daemon_is_connected()
    {
        var client = new FakeIpcClient([], available: true) { SettingsReply = new Ok<SettingsView, IpcError>(new SettingsView(new Dictionary<string, string> { [SettingKeys.Theme] = "Light", [SettingKeys.NotifyOnCompletion] = "true" })) };
        var theme = new FakeThemeService();
        var notifications = new FakeNotificationService();
        var selection = new ScopeSelectionViewModel(() => client, new FakeFolderPicker(null));
        var settings = new SettingsViewModel(RealLocalisation(), () => new FakeNavigationService(), TestAccountSetup.For(() => client, selection, new AccountsViewModel(() => client)), () => client, theme, () => notifications);
        var connection = new ConnectionViewModel(() => client, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        _ = new SettingsStartup(connection, [settings]);

        theme.Current.ShouldBeNull();
        connection.State = ConnectionState.Connected;

        theme.Current.ShouldBe("Light");
        notifications.Preferences.Completion.ShouldBeTrue();
    }
}
