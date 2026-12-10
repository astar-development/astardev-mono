using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Providers;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.Web.Components.Pages;
using AStarDev.FunctionalParadigm;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Web.TestsUnit.Components;

public sealed class ProvidersPageShould : WebComponentContext
{
    private static readonly AccountView Ada = new(Guid.NewGuid(), "ada@example.com", "OneDrive", AccountState.Connected);

    [Fact]
    public void show_a_card_per_connected_account()
    {
        UseClient(ClientWith(Ada));
        var page = Render<ProvidersPage>();

        RefreshAccounts(page);

        page.WaitForAssertion(() => page.FindAll(".provider-card").ShouldHaveSingleItem().TextContent.ShouldContain("ada@example.com"));
        page.FindAll(".providers-empty").ShouldBeEmpty();
    }

    [Fact]
    public void connect_an_account_by_sending_connect_account_to_the_daemon()
    {
        var client = ClientWith();
        UseClient(client);
        var page = Render<ProvidersPage>();

        page.Find(".add-provider").Click();
        page.WaitForAssertion(() => page.FindAll(".add-provider-choice").ShouldHaveSingleItem());
        page.Find(".add-provider-choice").Click();
        page.Find(".add-provider-continue").Click();
        page.Find(".add-provider-continue").Click();

        page.WaitForAssertion(() => client.Sent.ShouldHaveSingleItem().ShouldBeOfType<ConnectAccount>());
    }

    [Fact]
    public void ask_for_confirmation_before_removing_an_account()
    {
        var client = ClientWith(Ada);
        UseClient(client);
        var page = Render<ProvidersPage>();
        RefreshAccounts(page);
        page.WaitForAssertion(() => page.FindAll(".provider-card").ShouldHaveSingleItem());

        page.Find(".card-remove").Click();
        page.Find(".provider-removal input[type=checkbox]").Change(true);
        page.Find(".removal-confirm").Click();

        page.WaitForAssertion(() => client.Sent.ShouldHaveSingleItem().ShouldBe(new DisconnectAccount(Ada.Id)));
    }

    [Fact]
    public void open_the_account_settings_from_manage()
    {
        UseClient(ClientWith(Ada));
        var page = Render<ProvidersPage>();
        RefreshAccounts(page);

        page.WaitForAssertion(() => page.FindAll(".card-manage").ShouldHaveSingleItem());
        page.Find(".card-manage").Click();

        var uri = new Uri(Services.GetRequiredService<NavigationManager>().Uri);
        uri.AbsolutePath.ShouldBe("/settings");
        uri.Query.ShouldBe($"?target={Ada.Id}");
    }

    [Fact]
    public void say_why_when_the_daemon_is_unreachable()
    {
        var page = Render<ProvidersPage>();

        RefreshAccounts(page);

        page.WaitForAssertion(() => page.Find(".provider-error").TextContent.ShouldNotBeNullOrWhiteSpace());
    }

    [Fact]
    public void show_the_screen_in_the_chosen_language()
    {
        UseLanguage("es-ES");

        var page = Render<ProvidersPage>();

        page.Find("h1").TextContent.ShouldBe(Services.GetRequiredService<ILocalisationService>().Get(ProvidersText.Title));
        page.Find(".provider-health-summary").TextContent.ShouldContain("Inicio de sesión requerido");
    }

    private void RefreshAccounts(IRenderedComponent<ProvidersPage> page)
        => page.InvokeAsync(() => Services.GetRequiredService<AccountsViewModel>().RefreshCommand.Execute(null));

    private static FakeIpcClient ClientWith(params AccountView[] accounts) => new([], available: true)
    {
        AccountsReply = new Ok<AccountsView, IpcError>(new AccountsView(accounts)),
        ProvidersReply = new Ok<ProvidersView, IpcError>(new ProvidersView([new ProviderView("OneDrive", [ProviderCapability.SelectiveSync, ProviderCapability.DeltaSync])], []))
    };
}
