using System.Reflection;

var builder = DistributedApplication.CreateBuilder(args);

static string Project(string relative)
{
    var appHostDirectory = typeof(Program).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(static attribute => attribute.Key == "AppHostProjectDirectory")
        .Value ?? throw new InvalidOperationException("The AppHost project directory is not configured.");

    return Path.GetFullPath(Path.Combine(appHostDirectory, relative));
}

var socketPath = Path.Combine(
    Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } runtimeDir
        ? runtimeDir
        : Path.Combine(Path.GetTempPath(), Environment.UserName),
    "astardev-cloudsync",
    "daemon.sock");

var otlpEndpoint = builder.Configuration["ASPIRE_DASHBOARD_OTLP_ENDPOINT_URL"] ?? "";

var daemon = builder.AddDotnetProject("CloudSyncDaemon", Project("../../desktop/AStarDev.CloudSync/AStarDev.CloudSync.Daemon/AStarDev.CloudSync.Daemon.csproj"))
    .WithEnvironment("Ipc__SocketPath", socketPath)
    .WithEnvironment("OpenTelemetry__OtlpEndpoint", otlpEndpoint);

builder.AddDotnetProject("CloudSync", Project("../../desktop/AStarDev.CloudSync/AStarDev.CloudSync.UI/AStarDev.CloudSync.UI.csproj"))
    .WithEnvironment("Ipc__SocketPath", socketPath)
    .WithEnvironment("ApplicationInsights__ConnectionString", "")
    .WithEnvironment("OpenTelemetry__OtlpEndpoint", otlpEndpoint)
    .WaitFor(daemon);

builder.AddDotnetProject("CloudSyncWeb", Project("../../desktop/AStarDev.CloudSync/AStarDev.CloudSync.Web/AStarDev.CloudSync.Web.csproj"))
    .WithHttpEndpoint(env: "CloudSyncWeb__Port")
    .WithEnvironment("Ipc__SocketPath", socketPath)
    .WithEnvironment("OpenTelemetry__OtlpEndpoint", otlpEndpoint)
    .WaitFor(daemon);

builder.AddDotnetProject("WallhavenScraper", Project("../../desktop/AStarDev.WallhavenScraper/AStarDev.WallhavenScraper/AStarDev.WallhavenScraper.csproj"))
    .WithEnvironment("Ipc__SocketPath", socketPath)
    .WithEnvironment("ApplicationInsights__ConnectionString", "")
    .WithEnvironment("OpenTelemetry__OtlpEndpoint", otlpEndpoint);

builder.Build().Run();
