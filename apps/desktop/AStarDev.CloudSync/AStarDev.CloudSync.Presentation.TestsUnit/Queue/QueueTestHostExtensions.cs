using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AStarDev.CloudSync.Presentation.TestsUnit.Queue;

internal static class QueueTestHostExtensions
{
    public static T Screen<T>(this IHost host) where T : class
        => host.Services.GetRequiredService<T>();
}
