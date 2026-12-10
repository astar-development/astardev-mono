using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Providers;
using AStarDev.CloudSync.Presentation.Settings;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.Web.Components.Layout;
using AStarDev.CloudSync.Web.Hosting;
using AStarDev.CloudSync.Web.Theming;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Web.TestsUnit.Components;

public sealed class MainLayoutShould : WebComponentContext
{
    [Fact]
    public void load_the_accounts_and_saved_settings_of_the_circuit_when_the_daemon_link_comes_up()
    {
        Services.AddScoped<CircuitDispatcher>();
        UseClient(new FakeIpcClient([], available: true)
        {
            AccountsReply = new Ok<AccountsView, IpcError>(new AccountsView([new AccountView(Guid.NewGuid(), "ada@example.com", "OneDrive", AccountState.Connected)])),
            SettingsReply = new Ok<SettingsView, IpcError>(new SettingsView(new Dictionary<string, string> { [SettingKeys.Theme] = "Light" }))
        });
        var layout = Render<MainLayout>();

        layout.InvokeAsync(() => Services.GetRequiredService<ConnectionViewModel>().State = ConnectionState.Connected);

        layout.WaitForAssertion(() =>
        {
            Services.GetRequiredService<AccountsViewModel>().Accounts.ShouldHaveSingleItem();
            Services.GetRequiredService<CssThemeService>().Current.ShouldBe("Light");
        });
    }
}
