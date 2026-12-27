using Aspire.Hosting;
using AStarDev.AppHost;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.AppHost.TestsIntegration;

public sealed class AppHostShould
{
    [Fact]
    public async Task start_the_daemon_and_ui_resources()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AStarDev_AppHost>(cancellationToken);

        await using var app = await builder.BuildAsync(cancellationToken);

        var names = builder.Resources.Select(static resource => resource.Name).ToList();
        names.ShouldContain("CloudSyncDaemon");
        names.ShouldContain("CloudSync");
        names.ShouldContain("WallhavenScraper");
        names.ShouldContain("PhotoAndFileManager");
        names.ShouldContain("CloudSyncWeb");
    }

    [Fact]
    public async Task make_the_ui_wait_for_the_daemon()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AStarDev_AppHost>(cancellationToken);

        await using var app = await builder.BuildAsync(cancellationToken);

        var ui = builder.Resources.Single(static resource => resource.Name == "CloudSync");
        ui.Annotations.OfType<WaitAnnotation>().Select(static wait => wait.Resource.Name).ShouldContain("CloudSyncDaemon");
        builder.Resources.Single(static resource => resource.Name == "CloudSyncWeb").Annotations.OfType<WaitAnnotation>().Select(static wait => wait.Resource.Name).ShouldContain("CloudSyncDaemon");
        builder.Resources.Single(static resource => resource.Name == "PhotoAndFileManager").Annotations.OfType<WaitAnnotation>().Select(static wait => wait.Resource.Name).ShouldContain("CloudSyncDaemon");
    }

    [Fact]
    public async Task give_the_web_ui_an_http_endpoint_its_port_setting_names()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AStarDev_AppHost>(cancellationToken);

        await using var app = await builder.BuildAsync(cancellationToken);

        var web = builder.Resources.Single(static resource => resource.Name == "CloudSyncWeb");
        var endpoint = web.Annotations.OfType<EndpointAnnotation>().ShouldHaveSingleItem();
        endpoint.UriScheme.ShouldBe("http");
        endpoint.TargetPort.ShouldBeNull();
        web.Annotations.OfType<EnvironmentCallbackAnnotation>().ShouldNotBeEmpty();
    }

    [Fact]
    public async Task give_the_daemon_and_ui_the_same_socket_path()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AStarDev_AppHost>(cancellationToken);

        await using var app = await builder.BuildAsync(cancellationToken);

        var daemon = builder.Resources.Single(static resource => resource.Name == "CloudSyncDaemon");
        var ui = builder.Resources.Single(static resource => resource.Name == "CloudSync");
        var daemonPath = await EnvironmentValue(builder.ExecutionContext, daemon, "Ipc__SocketPath", cancellationToken);
        var uiPath = await EnvironmentValue(builder.ExecutionContext, ui, "Ipc__SocketPath", cancellationToken);
        daemonPath.ShouldNotBeNullOrWhiteSpace();
        uiPath.ShouldBe(daemonPath);
        (await EnvironmentValue(builder.ExecutionContext, builder.Resources.Single(static resource => resource.Name == "WallhavenScraper"), "Ipc__SocketPath", cancellationToken)).ShouldBe(daemonPath);
        (await EnvironmentValue(builder.ExecutionContext, builder.Resources.Single(static resource => resource.Name == "PhotoAndFileManager"), "Ipc__SocketPath", cancellationToken)).ShouldBe(daemonPath);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("/tmp/run/photomanager.sock")]
    public async Task give_the_photo_manager_and_the_scraper_the_same_photo_manager_socket_path(string? configured)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AStarDev_AppHost>(configured is null ? [] : [$"PhotoManager:SocketPath={configured}"], cancellationToken);

        await using var app = await builder.BuildAsync(cancellationToken);

        foreach (var name in new[] { "PhotoAndFileManager", "WallhavenScraper" })
        {
            var resource = builder.Resources.Single(candidate => candidate.Name == name);
            (await EnvironmentValue(builder.ExecutionContext, resource, "PhotoManager__SocketPath", cancellationToken)).ShouldBe(configured ?? AppHostSettings.DefaultPhotoManagerSocketPath());
        }
    }

    [Fact]
    public async Task send_the_daemon_and_ui_telemetry_to_the_dashboard()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AStarDev_AppHost>(["ASPIRE_DASHBOARD_OTLP_ENDPOINT_URL=http://localhost:19213"], cancellationToken);

        await using var app = await builder.BuildAsync(cancellationToken);

        foreach (var name in new[] { "CloudSyncDaemon", "CloudSync", "CloudSyncWeb", "WallhavenScraper", "PhotoAndFileManager" })
        {
            var resource = builder.Resources.Single(candidate => candidate.Name == name);
            (await EnvironmentValue(builder.ExecutionContext, resource, "OpenTelemetry__OtlpEndpoint", cancellationToken)).ShouldBe("http://localhost:19213");
        }
    }

    [Fact]
    public async Task propagate_the_apphost_environment_to_the_photo_manager()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AStarDev_AppHost>(cancellationToken);

        await using var app = await builder.BuildAsync(cancellationToken);

        var photoManager = builder.Resources.Single(static resource => resource.Name == "PhotoAndFileManager");
        (await EnvironmentValue(builder.ExecutionContext, photoManager, "DOTNET_ENVIRONMENT", cancellationToken)).ShouldBe(builder.Environment.EnvironmentName);
    }

    [Fact]
    public async Task give_the_daemon_the_configured_socket_databases_and_provider()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AStarDev_AppHost>(
            ["Ipc:SocketPath=/tmp/run/daemon.sock", "Database:Path=/tmp/run/cloudsync.db", "Telemetry:Database:Path=/tmp/run/telemetry.db", "CloudSync:Provider=Fake", "CloudSync:FakeTreeSize=50"],
            cancellationToken);

        await using var app = await builder.BuildAsync(cancellationToken);

        var daemon = builder.Resources.Single(static resource => resource.Name == "CloudSyncDaemon");
        (await EnvironmentValue(builder.ExecutionContext, daemon, "Ipc__SocketPath", cancellationToken)).ShouldBe("/tmp/run/daemon.sock");
        (await EnvironmentValue(builder.ExecutionContext, daemon, "Database__Path", cancellationToken)).ShouldBe("/tmp/run/cloudsync.db");
        (await EnvironmentValue(builder.ExecutionContext, daemon, "Telemetry__Database__Path", cancellationToken)).ShouldBe("/tmp/run/telemetry.db");
        (await EnvironmentValue(builder.ExecutionContext, daemon, "CloudSync__Provider", cancellationToken)).ShouldBe("Fake");
        (await EnvironmentValue(builder.ExecutionContext, daemon, "CloudSync__FakeTreeSize", cancellationToken)).ShouldBe("50");
        (await EnvironmentValue(builder.ExecutionContext, builder.Resources.Single(static resource => resource.Name == "CloudSyncWeb"), "Ipc__SocketPath", cancellationToken)).ShouldBe("/tmp/run/daemon.sock");
    }

    [Fact]
    public async Task leave_the_daemon_databases_and_provider_to_their_defaults_without_overrides()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AStarDev_AppHost>(cancellationToken);

        await using var app = await builder.BuildAsync(cancellationToken);

        var daemon = builder.Resources.Single(static resource => resource.Name == "CloudSyncDaemon");
        (await EnvironmentValue(builder.ExecutionContext, daemon, "Ipc__SocketPath", cancellationToken)).ShouldBe(AppHostSettings.DefaultSocketPath());
        foreach (var name in new[] { "Database__Path", "Telemetry__Database__Path", "CloudSync__Provider", "CloudSync__FakeTreeSize" })
        {
            (await EnvironmentValue(builder.ExecutionContext, daemon, name, cancellationToken)).ShouldBeNull();
        }
    }

    [Fact]
    public async Task skip_the_desktop_apps_when_asked()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AStarDev_AppHost>(["CloudSync:SkipDesktopApps=true"], cancellationToken);

        await using var app = await builder.BuildAsync(cancellationToken);

        var names = builder.Resources.Select(static resource => resource.Name).ToList();
        names.ShouldContain("CloudSyncDaemon");
        names.ShouldContain("CloudSyncWeb");
        names.ShouldNotContain("CloudSync");
        names.ShouldNotContain("WallhavenScraper");
        names.ShouldNotContain("PhotoAndFileManager");
    }

    private static async Task<string?> EnvironmentValue(DistributedApplicationExecutionContext executionContext, IResource resource, string name, CancellationToken cancellationToken)
    {
        var configuration = await ExecutionConfigurationBuilder
            .Create(resource)
            .WithEnvironmentVariablesConfig()
            .BuildAsync(executionContext, NullLogger.Instance, cancellationToken);

        return configuration.EnvironmentVariables.FirstOrDefault(variable => variable.Key == name).Value;
    }
}
