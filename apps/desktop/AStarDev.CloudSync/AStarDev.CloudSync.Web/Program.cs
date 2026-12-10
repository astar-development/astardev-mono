using System.Net;
using AStarDev.CloudSync.Web.Components;
using AStarDev.CloudSync.Web.Composition;
using AStarDev.CloudSync.Web.Thumbnails;
using Microsoft.AspNetCore.Diagnostics;

var builder = WebApplication.CreateBuilder(args);

// Localhost only, with no sign-in: anyone who can reach the port controls the user's sync.
builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, builder.Configuration.GetValue("CloudSyncWeb:Port", 5180)));
builder.Services.AddCloudSyncWeb();

var app = builder.Build();

app.UseWhen(
    context => !context.Request.Path.StartsWithSegments("/api") &&
               (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method)),
    branch =>
    {
        branch.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
        branch.Use(async (context, next) =>
        {
            await next(context);
            // Status-code pages otherwise re-execute for every empty 4xx or 5xx response.
            if (context.Response.StatusCode != StatusCodes.Status404NotFound &&
                context.Features.Get<IStatusCodePagesFeature>() is { } statusCodePages)
                statusCodePages.Enabled = false;
        });
    });
app.UseRouting();
app.UseAntiforgery();
app.MapStaticAssets();
app.MapGet("/api/search/thumbnail", SearchThumbnailEndpoint.GetAsync);
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

await app.RunAsync();
