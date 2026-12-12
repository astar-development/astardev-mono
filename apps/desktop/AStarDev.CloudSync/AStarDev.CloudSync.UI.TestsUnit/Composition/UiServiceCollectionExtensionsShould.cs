using System.Diagnostics;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Dashboard;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.CloudSync.Presentation.Theming;
using AStarDev.CloudSync.UI.Composition;
using AStarDev.CloudSync.UI.Home;
using AStarDev.CloudSync.UI.Localisation;
using AStarDev.CloudSync.Presentation.Providers;
using AStarDev.CloudSync.Presentation.Settings;
using AStarDev.CloudSync.Presentation.SyncScopes;
using AStarDev.SingleInstance;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Trace;

namespace AStarDev.CloudSync.UI.TestsUnit.Composition;

public sealed class UiServiceCollectionExtensionsShould
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static IHost CreateHost(string? otlpEndpoint = null)
    {
        var builder = Host.CreateApplicationBuilder();
        if (otlpEndpoint is not null) builder.Configuration["OpenTelemetry:OtlpEndpoint"] = otlpEndpoint;
        builder.Services.AddCloudSyncUi();

        return builder.Build();
    }

    [Fact]
    public async Task export_telemetry_as_the_ui_service()
    {
        using var host = CreateHost();
        await host.StartAsync(Token);

        var serviceName = host.Services.GetRequiredService<TracerProvider>().GetResource().Attributes.ToDictionary(pair => pair.Key, pair => pair.Value)["service.name"];
        var loggerProviders = host.Services.GetServices<ILoggerProvider>().Select(provider => provider.GetType()).ToList();
        await host.StopAsync(Token);

        serviceName.ShouldBe("astardev-cloudsync-ui");
        loggerProviders.ShouldContain(typeof(OpenTelemetryLoggerProvider));
    }

    [Fact]
    public void compose_the_single_instance_guard_and_options_for_the_ui()
    {
        using var host = CreateHost();

        host.Services.GetRequiredService<ISingleInstanceGuard>().ShouldNotBeNull();
        host.Services.GetRequiredService<SingleInstanceOptions>().Name.ShouldBe("ui");
    }

    [Fact]
    public void compose_localisation_from_the_embedded_feature_files_in_en_gb()
    {
        using var host = CreateHost();

        var localisation = host.Services.GetRequiredService<ILocalisationService>();

        localisation.Language.ShouldBe("en-GB");
        localisation.Get(CommonText.AppTitle).ShouldBe("AStar Cloud Sync");
        localisation.Get(LocalisationKey.From("Common.Missing")).ShouldBe("!Common.Missing!");
    }

    [Fact]
    public void compose_localisation_with_every_embedded_language()
    {
        using var host = CreateHost();

        host.Services.GetRequiredService<ILocalisationService>().Languages.ShouldBe(["en-GB", "es-ES"]);
    }

    [Fact]
    public void rebuild_the_rail_and_follow_the_culture_when_the_language_changes()
    {
        using var host = CreateHost();
        var main = host.Services.GetRequiredService<MainViewModel>();
        _ = host.Services.GetRequiredService<LanguageRefresh>();
        var before = main.Destinations;

        host.Services.GetRequiredService<ILocalisationService>().Use("es-ES");

        main.Destinations.ShouldNotBeSameAs(before);
        main.Destinations.Select(destination => destination.Id).ShouldBe(before.Select(destination => destination.Id));
        host.Services.GetRequiredService<ICultureService>().Culture.Name.ShouldBe("es-ES");
    }

    [Fact]
    public void compose_one_culture_service_for_en_gb_formatting()
    {
        using var host = CreateHost();

        var culture = host.Services.GetRequiredService<ICultureService>();

        culture.ShouldBeSameAs(host.Services.GetRequiredService<ICultureService>());
        culture.Culture.Name.ShouldBe("en-GB");
    }

    [Fact]
    public void compose_a_theme_service_with_no_theme_applied_yet()
    {
        using var host = CreateHost();

        host.Services.GetRequiredService<IThemeService>().Current.ShouldBeNull();
    }

    [Fact]
    public void compose_the_settings_startup_with_the_settings_screen_and_the_themes_that_exist()
    {
        using var host = CreateHost();

        host.Services.GetRequiredService<SettingsStartup>().ShouldBeSameAs(host.Services.GetRequiredService<SettingsStartup>());
        host.Services.GetServices<IScreen>().OfType<SettingsViewModel>().Single().Themes.ShouldBe(["System", "Dark", "Light", "Hacker", "Purple Unicorn"]);
    }

    [Fact]
    public async Task collect_the_ipc_spans_of_the_client()
    {
        using var host = CreateHost();
        await host.StartAsync(Token);
        using var source = new ActivitySource("AStarDev.CloudSync.IPC");

        var collected = source.HasListeners();
        await host.StopAsync(Token);

        collected.ShouldBeTrue();
    }

    [Fact]
    public async Task start_with_the_otlp_endpoint_from_the_existing_configuration_key()
    {
        using var host = CreateHost("http://localhost:4317");

        await host.StartAsync(Token);
        host.Services.GetRequiredService<TracerProvider>().ShouldNotBeNull();
        await host.StopAsync(Token);
    }

    [Fact]
    public async Task fail_to_start_when_the_otlp_endpoint_is_malformed() => await Should.ThrowAsync<OptionsValidationException>(async () =>
                                                                                  {
                                                                                      using var host = CreateHost("not a uri");
                                                                                      await host.StartAsync(Token);
                                                                                  });

    [Fact]
    public void register_the_account_setup_view_models_as_the_shared_singletons()
    {
        using var host = CreateHost();

        var setup = host.Services.GetRequiredService<AccountSetupViewModels>();

        setup.ShouldBeSameAs(host.Services.GetRequiredService<AccountSetupViewModels>());
        setup.Accounts.ShouldBeSameAs(host.Services.GetRequiredService<AccountsViewModel>());
        setup.Connect.ShouldBeSameAs(host.Services.GetRequiredService<ConnectViewModel>());
        setup.Folders.ShouldBeSameAs(host.Services.GetRequiredService<FolderTreeViewModel>());
        setup.Selection.ShouldBeSameAs(host.Services.GetRequiredService<ScopeSelectionViewModel>());
        setup.Connection.ShouldBeSameAs(host.Services.GetRequiredService<ConnectionViewModel>());
    }

    [Fact]
    public void register_the_dashboard_source()
    {
        using var host = CreateHost();

        host.Services.GetRequiredService<IDashboardSource>().ShouldBeOfType<IpcDashboardSource>();
        host.Services.GetServices<IScreen>().OfType<DashboardViewModel>().ShouldHaveSingleItem();
    }
}
