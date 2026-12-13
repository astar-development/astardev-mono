using AStarDev.FunctionalParadigm;
using AStarDev.LoggingOTel;
using AStarDev.WallhavenScraper.CloudSync;
using AStarDev.WallhavenScraper.Composition;
using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Database;
using AStarDev.WallhavenScraper.Localisation;
using AStarDev.WallhavenScraper.Scraping;
using AStarDev.WallhavenScraper.Settings;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AStarDev.WallhavenScraper.Application;

/// <summary>Avalonia application root: composes the services, migrates the database and opens the settings window.</summary>
public partial class App : Avalonia.Application
{
    /// <summary>Loads the styles declared in <c>App.axaml</c>.</summary>
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <summary>
    /// Builds the host, with logs exported over OTLP to the <c>OpenTelemetry:OtlpEndpoint</c> setting like the CloudSync UI, opens the main window, makes the accent follow the latest wallpaper,
    /// then migrates the database, loads the settings into it and starts the CloudSync link. Other lifetimes get no window.
    /// </summary>
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var host = CreateHost();
            var shutdown = new CancellationTokenSource();
            desktop.Exit += (_, _) =>
            {
                shutdown.Cancel();
                host.Dispose();
            };
            // The host takes SIGTERM (an Aspire stop) away from the runtime, so close the window when the host stops.
            _ = host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping.Register(() => Dispatcher.UIThread.Post(() => desktop.Shutdown()));
            LocalisationHost.Service = host.Services.GetRequiredService<LocalisationService>();
            var settings = host.Services.GetRequiredService<SettingsViewModel>();
            desktop.MainWindow = new MainWindow { DataContext = host.Services.GetRequiredService<MainWindowViewModel>() };
            var scrape = host.Services.GetRequiredService<ScrapeViewModel>();
            scrape.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ScrapeViewModel.Accent)) AccentColour.Apply(Resources, scrape.Accent);
            };
            _ = StartAsync(host, settings, shutdown.Token);
        }

        base.OnFrameworkInitializationCompleted();
    }

    internal static IHost CreateHost(string? databasePath = null)
    {
        var builder = Host.CreateApplicationBuilder();
        _ = builder.Logging.ConfigureOTelLogging(builder.Configuration, ScraperServiceCollectionExtensions.ServiceName);
        _ = builder.Services.AddWallhavenScraper(databasePath ?? ScraperDatabase.DefaultPath());

        return builder.Build();
    }

    private static async Task StartAsync(IHost host, SettingsViewModel settings, CancellationToken cancellationToken)
    {
        _ = await Try.RunAsync(async token =>
        {
            await host.StartAsync(token);

            return Unit.Instance;
        }, cancellationToken);
        if (await host.Services.GetRequiredService<ScraperDatabase>().MigrateAsync(cancellationToken) is Fail<Unit, ScraperError> failure)
        {
            settings.ReportStartupFailure(failure.Error);
            return;
        }

        await settings.LoadAsync(cancellationToken);
        await host.Services.GetRequiredService<CloudSyncViewModel>().RunAsync(cancellationToken);
    }
}
