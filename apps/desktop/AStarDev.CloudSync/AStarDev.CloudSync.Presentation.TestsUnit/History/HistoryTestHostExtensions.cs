using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AStarDev.CloudSync.Presentation.TestsUnit.History;

internal static class HistoryTestHostExtensions
{
    public static T Screen<T>(this IHost host) where T : class
        => host.Services.GetRequiredService<T>();
}
