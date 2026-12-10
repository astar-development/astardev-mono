using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Composition;
using AStarDev.CloudSync.Presentation.Exports;
using AStarDev.CloudSync.Presentation.Platform;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;

internal static class OperationScreensHost
{
    public static IHost Create(IIpcClient? client = null, TimeProvider? time = null, IExportSink? exportSink = null, IUriLauncher? launcher = null, IFilePicker? filePicker = null)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddSingleton(time ?? new UtcZoneTime());
        builder.Services.AddSingleton<Func<IIpcClient>>(_ => () => client ?? new FakeIpcClient([], available: false));
        builder.Services.AddSingleton(exportSink ?? new FakeExportSink());
        builder.Services.AddSingleton(launcher ?? new FakeUriLauncher());
        builder.Services.AddSingleton(filePicker ?? new FakeFilePicker(null));
        builder.Services.AddCloudSyncPresentation(ServiceLifetime.Singleton, _ => action => action());

        return builder.Build();
    }
}
