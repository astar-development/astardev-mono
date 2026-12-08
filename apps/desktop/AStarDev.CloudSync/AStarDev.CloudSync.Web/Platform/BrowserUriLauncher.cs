using AStarDev.CloudSync.Presentation.Platform;
using Microsoft.JSInterop;

namespace AStarDev.CloudSync.Web.Platform;

/// <summary>Opens a web address in a new browser tab.</summary>
/// <param name="js">The circuit's script runtime.</param>
internal sealed class BrowserUriLauncher(IJSRuntime js) : IUriLauncher
{
    /// <inheritdoc />
    public async Task<bool> LaunchAsync(Uri uri, CancellationToken cancellationToken)
    {
        if (!uri.IsAbsoluteUri) return false;

        try
        {
            await js.InvokeVoidAsync("cloudSync.openTab", cancellationToken, uri.AbsoluteUri);

            return true;
        }
        catch (JSException)
        {
            return false;
        }
        catch (JSDisconnectedException)
        {
            return false;
        }
    }
}
