using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Notifications;
using AStarDev.CloudSync.Presentation.Settings;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.Web.Components.Pages;
using AStarDev.CloudSync.Web.Theming;
using AStarDev.FunctionalParadigm;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Web.TestsUnit.Components;

public sealed class SettingsPageShould : WebComponentContext
{
    [Fact]
    public void show_the_settings_the_daemon_holds()
    {
        UseClient(new FakeIpcClient([], available: true) { SettingsReply = Settings((SettingKeys.AuditRetentionDays, "30")) });

        var page = Render<SettingsPage>();

        page.WaitForAssertion(() => page.Find("input.retention-audit").GetAttribute("value").ShouldBe("30"));
    }

    [Theory]
    [InlineData("Metrics", "/metrics")]
    [InlineData("Logs", "/logs")]
    [InlineData("Traces", "/traces")]
    [InlineData("Diagnostics", "/diagnostics")]
    public void open_each_advanced_screen_page_from_the_advanced_section(string title, string route)
    {
        UseClient(new FakeIpcClient([], available: true));
        var page = Render<SettingsPage>();

        Category(page, "Advanced").Click();
        page.FindAll(".settings-advanced-link").Select(link => link.TextContent.Trim()).ShouldBe(["Metrics", "Logs", "Traces", "Diagnostics"]);
        page.FindAll(".settings-advanced-link").Single(link => link.TextContent.Trim() == title).Click();

        new Uri(Services.GetRequiredService<NavigationManager>().Uri).AbsolutePath.ShouldBe(route);
    }

    [Fact]
    public void apply_and_save_the_theme_through_the_web_theme_service()
    {
        var client = new FakeIpcClient([], available: true);
        UseClient(client);
        var page = Render<SettingsPage>();
        page.WaitForAssertion(() => Services.GetRequiredService<CssThemeService>().Current.ShouldBe("Dark"));

        Category(page, "Appearance").Click();
        page.Find("select.settings-theme").Change("Light");
        page.Find(".settings-save").Click();

        page.WaitForAssertion(() => Services.GetRequiredService<CssThemeService>().Current.ShouldBe("Light"));
        client.Sent.ShouldContain(new SetSetting(SettingKeys.Theme, "Light"));
    }

    [Fact]
    public void apply_the_notification_preferences_through_the_web_notification_service()
    {
        UseClient(new FakeIpcClient([], available: true));
        var page = Render<SettingsPage>();

        Category(page, "Notifications").Click();
        page.Find("input.notify-conflicts").Change(false);
        page.Find(".settings-save").Click();

        page.WaitForAssertion(() => Services.GetRequiredService<INotificationService>().Preferences.Conflicts.ShouldBeFalse());
    }

    [Fact]
    public async Task follow_a_folder_that_takes_the_place_of_another_row()
    {
        UseClient(new FakeIpcClient([], available: true)
        {
            FoldersReply = query => new Ok<RemoteFoldersView, IpcError>(query switch
            {
                { ParentId: null } => new RemoteFoldersView(2, [new RemoteFolderView("docs", "Documents"), new RemoteFolderView("rep", "Reports")]),
                _ => new RemoteFoldersView(1, [new RemoteFolderView("a", "a.txt") { IsFile = true }])
            })
        });
        var page = Render<SettingsPage>();
        Category(page, "Sync").Click();
        var settings = Services.GetRequiredService<SettingsViewModel>();
        settings.Selection.AccountId = FakeIpcClient.KnownAccount;
        var tree = settings.Folders;
        await page.InvokeAsync(() => tree.RefreshAsync(Xunit.TestContext.Current.CancellationToken));
        page.WaitForAssertion(() => page.FindAll(".folder-expand").Count.ShouldBe(2));
        var reports = tree.Roots[1];
        await page.InvokeAsync(() => tree.Roots.RemoveAt(1));
        await page.InvokeAsync(() => tree.Roots[0] = reports);

        await page.InvokeAsync(() => reports.IsExpanded = true);

        page.WaitForAssertion(() => page.FindAll(".folder-name").Select(name => name.TextContent).ShouldBe(["Reports", "a.txt"]));
    }

    [Fact]
    public void fill_the_local_folder_from_the_server_folder_picker()
    {
        var root = Directory.CreateTempSubdirectory("cloudsync-settings-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "Docs"));
            UseFolderPickerStart(root);
            UseClient(new FakeIpcClient([], available: true));
            var page = Render<SettingsPage>();

            Category(page, "Sync").Click();
            page.Find("button.browse").Click();
            page.Find(".folder-picker-folder").Click();
            page.Find(".folder-picker-choose").Click();

            page.WaitForAssertion(() => page.Find("input.local-root").GetAttribute("value").ShouldBe(Path.Combine(root, "Docs")));
            page.FindAll(".folder-picker").ShouldBeEmpty();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ask_before_stopping_the_daemon()
    {
        var client = new FakeIpcClient([], available: true);
        UseClient(client);
        var page = Render<SettingsPage>();

        Category(page, "Advanced").Click();
        page.Find(".daemon-stop").Click();

        page.Find(".daemon-confirmation").TextContent.ShouldNotBeNullOrWhiteSpace();
        client.Sent.ShouldBeEmpty();
        page.Find(".daemon-confirm").Click();

        page.WaitForAssertion(() => client.Sent.ShouldHaveSingleItem().ShouldBe(new StopDaemon(false)));
    }

    [Fact]
    public void show_the_screen_in_the_chosen_language()
    {
        UseLanguage("es-ES");

        var page = Render<SettingsPage>();

        page.Find("h1").TextContent.ShouldBe(Services.GetRequiredService<ILocalisationService>().Get(SettingsText.Title));
        page.FindAll(".settings-category").Select(category => category.TextContent.Trim()).ShouldContain("Sincronización");
    }

    private static AngleSharp.Dom.IElement Category(IRenderedComponent<SettingsPage> page, string title)
        => page.FindAll(".settings-category").Single(category => category.TextContent.Trim() == title);

    private static Result<SettingsView, IpcError> Settings(params (string Name, string Value)[] values)
        => new Ok<SettingsView, IpcError>(new SettingsView(values.ToDictionary(value => value.Name, value => value.Value)));
}
