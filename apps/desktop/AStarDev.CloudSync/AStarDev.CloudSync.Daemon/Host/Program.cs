using AStarDev.CloudSync.Daemon;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

// Composition root (doc 14). Runs standalone; AppHost only orchestrates.
// The content root is the output folder, not the working directory, so appsettings.json loads however the daemon is started.
var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { Args = args, ContentRootPath = AppContext.BaseDirectory });

builder.Services.AddCloudSyncDaemon();

var host = builder.Build();
var exit = host.Services.GetRequiredService<DaemonExit>();
await host.RunAsync();

return exit.Code;
