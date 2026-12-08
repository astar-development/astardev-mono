using System.Net;
using AStarDev.CloudSync.Web.Components;
using AStarDev.CloudSync.Web.Composition;
using AStarDev.CloudSync.Web.Thumbnails;

var builder = WebApplication.CreateBuilder(args);

// Localhost only, with no sign-in: anyone who can reach the port controls the user's sync.
builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, builder.Configuration.GetValue("CloudSyncWeb:Port", 5180)));
builder.Services.AddCloudSyncWeb();

var app = builder.Build();

app.UseAntiforgery();
app.MapStaticAssets();
app.MapGet("/api/search/thumbnail", SearchThumbnailEndpoint.GetAsync);
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

await app.RunAsync();
