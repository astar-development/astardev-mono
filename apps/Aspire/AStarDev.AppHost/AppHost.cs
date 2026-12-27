using System.Reflection;
using AStarDev.AppHost;
using Microsoft.Extensions.Configuration;

var builder = DistributedApplication.CreateBuilder(args);

static string Project(string relative)
{
    var appHostDirectory = typeof(Program).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(static attribute => attribute.Key == "AppHostProjectDirectory")
        .Value ?? throw new InvalidOperationException("The AppHost project directory is not configured.");

    return Path.GetFullPath(Path.Combine(appHostDirectory, relative));
}

var socketPath = builder.Configuration[AppHostSettings.SocketPathKey] is { Length: > 0 } configuredSocketPath ? configuredSocketPath : AppHostSettings.DefaultSocketPath();

var photoManagerSocketPath = builder.Configuration[AppHostSettings.PhotoManagerSocketPathKey] is { Length: > 0 } configuredPhotoManagerSocketPath
    ? configuredPhotoManagerSocketPath
    : AppHostSettings.DefaultPhotoManagerSocketPath();

var otlpEndpoint = builder.Configuration["ASPIRE_DASHBOARD_OTLP_ENDPOINT_URL"] ?? "";

var daemon = builder.AddDotnetProject("CloudSyncDaemon", Project("../../desktop/AStarDev.CloudSync/AStarDev.CloudSync.Daemon/AStarDev.CloudSync.Daemon.csproj"))
    .WithEnvironment("Ipc__SocketPath", socketPath)
    .WithEnvironment("OpenTelemetry__OtlpEndpoint", otlpEndpoint);

foreach (var (key, variable) in AppHostSettings.DaemonOverrides)
{
    if (builder.Configuration[key] is { Length: > 0 } value)
    {
        daemon.WithEnvironment(variable, value);
    }
}

if (!builder.Configuration.GetValue<bool>(AppHostSettings.SkipDesktopAppsKey))
{
    builder.AddDotnetProject("CloudSync", Project("../../desktop/AStarDev.CloudSync/AStarDev.CloudSync.UI/AStarDev.CloudSync.UI.csproj"))
        .WithEnvironment("Ipc__SocketPath", socketPath)
        .WithEnvironment("ApplicationInsights__ConnectionString", "")
        .WithEnvironment("OpenTelemetry__OtlpEndpoint", otlpEndpoint)
        .WaitFor(daemon);

    builder.AddDotnetProject("WallhavenScraper", Project("../../desktop/AStarDev.WallhavenScraper/AStarDev.WallhavenScraper/AStarDev.WallhavenScraper.csproj"))
        .WithEnvironment("Ipc__SocketPath", socketPath)
        .WithEnvironment("PhotoManager__SocketPath", photoManagerSocketPath)
        .WithEnvironment("ApplicationInsights__ConnectionString", "")
        .WithEnvironment("OpenTelemetry__OtlpEndpoint", otlpEndpoint);

    builder.AddDotnetProject("PhotoAndFileManager", Project("../../desktop/AStarDev.PhotoAndFileManager/AStarDev.PhotoAndFileManager/AStarDev.PhotoAndFileManager.csproj"))
        .WithEnvironment("Ipc__SocketPath", socketPath)
        .WithEnvironment("PhotoManager__SocketPath", photoManagerSocketPath)
        .WithEnvironment("OpenTelemetry__OtlpEndpoint", otlpEndpoint)
        .WithEnvironment("DOTNET_ENVIRONMENT", builder.Environment.EnvironmentName)
        .WaitFor(daemon);
}

builder.AddDotnetProject("CloudSyncWeb", Project("../../desktop/AStarDev.CloudSync/AStarDev.CloudSync.Web/AStarDev.CloudSync.Web.csproj"))
    .WithHttpEndpoint(env: "CloudSyncWeb__Port")
    .WithEnvironment("Ipc__SocketPath", socketPath)
    .WithEnvironment("OpenTelemetry__OtlpEndpoint", otlpEndpoint)
    .WaitFor(daemon);

builder.Build().Run();
