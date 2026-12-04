using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.UI.Navigation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using AStarDev.CloudSync.UI.Composition;
using AStarDev.CloudSync.UI.Platform;

namespace AStarDev.CloudSync.UI.TestsUnit.TestSupport;

internal static class OperationScreensHost
{
    public static IHost Create(IIpcClient? client = null, TimeProvider? time = null, IFilePicker? filePicker = null, IUriLauncher? launcher = null)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddCloudSyncUi();
        if (client is not null) builder.Services.AddSingleton<Func<IIpcClient>>(_ => () => client);
        if (time is not null) builder.Services.AddSingleton(time);
        if (filePicker is not null) builder.Services.AddSingleton(filePicker);

        if (launcher is not null) builder.Services.AddSingleton(launcher);

        return builder.Build();
    }

    public static T Screen<T>(this IHost host) => host.Services.GetServices<IScreen>().OfType<T>().Single();
}
