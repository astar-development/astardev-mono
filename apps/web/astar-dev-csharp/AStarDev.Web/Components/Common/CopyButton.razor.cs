using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace AStarDev.Web.Components.Common;

public partial class CopyButton : ComponentBase
{
    [Parameter, EditorRequired]
    public string Text { get; set; } = string.Empty;

    private bool supported;
    private bool copied;
    private string liveRegionText = string.Empty;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
            return;

        try
        {
            supported = await JsRuntime.InvokeAsync<bool>("astarClipboard.isSupported", []);
        }
        catch (JSException exception)
        {
            ComponentInteropLog.InvocationFailed(Logger, exception, nameof(CopyButton), "check clipboard support");
        }

        StateHasChanged();
    }

    private async Task CopyToClipboardAsync()
    {
        bool success;

        try
        {
            success = await JsRuntime.InvokeAsync<bool>("astarClipboard.copy", [Text]);
        }
        catch (JSException exception)
        {
            ComponentInteropLog.InvocationFailed(Logger, exception, nameof(CopyButton), "copy to clipboard");
            return;
        }

        if (!success)
            return;

        copied = true;
        liveRegionText = "Copied to clipboard";
        _ = ResetAfterDelayAsync();
    }

    private async Task ResetAfterDelayAsync()
    {
        await Task.Delay(2000);
        copied = false;
        liveRegionText = string.Empty;
        await InvokeAsync(StateHasChanged);
    }
}
