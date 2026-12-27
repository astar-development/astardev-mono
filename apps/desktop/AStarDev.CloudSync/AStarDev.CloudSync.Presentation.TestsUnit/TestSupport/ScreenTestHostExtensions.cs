using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;

internal static class ScreenTestHostExtensions
{
    /// <summary>Resolves a shared screen registered on the test host.</summary>
    /// <typeparam name="TScreen">The screen type.</typeparam>
    /// <param name="host">The host that composes the shared screens.</param>
    public static TScreen Screen<TScreen>(this IHost host)
        where TScreen : class
        => host.Services.GetRequiredService<TScreen>();
}
