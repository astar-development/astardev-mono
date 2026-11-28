using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.OneDrive.TestsUnit;

internal static class OneDriveTestHost
{
    public static IHost Create(string? stallTimeout = null)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        if (stallTimeout is not null) builder.Configuration[$"{OneDriveSettings.ConfigurationSection}:{nameof(OneDriveSettings.StallTimeout)}"] = stallTimeout;
        builder.Services.AddOneDriveProvider();

        return builder.Build();
    }
}
