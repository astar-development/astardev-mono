using AStarDev.Web.Navigation;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace AStarDev.Web.Components.Common;

public partial class MobileMenu : ComponentBase, IAsyncDisposable
{
    [Parameter, EditorRequired]
    public string GithubUrl { get; set; } = string.Empty;

    [Parameter, EditorRequired]
    public string NugetUrl { get; set; } = string.Empty;

    private ElementReference drawerElement;
    private ElementReference triggerElement;
    private DotNetObjectReference<MobileMenu>? dotNetRef;
    private bool isOpen;

    private bool IsActive(string href) => SiteNavigation.IsActive(href, new Uri(Navigation.Uri).AbsolutePath);

    private Task ToggleAsync() => isOpen ? CloseAsync() : OpenAsync();

    private async Task OpenAsync()
    {
        isOpen = true;
        StateHasChanged();
        dotNetRef ??= DotNetObjectReference.Create(this);

        try
        {
            await JsRuntime.InvokeVoidAsync("astarMobileMenu.attach", drawerElement, triggerElement, dotNetRef);
        }
        catch (JSException exception)
        {
            ComponentInteropLog.InvocationFailed(Logger, exception, nameof(MobileMenu), "attach menu");
        }
    }

    private async Task CloseAsync()
    {
        isOpen = false;
        await DetachAsync();
    }

    [JSInvokable]
    public async Task CloseFromJsAsync()
    {
        isOpen = false;
        await InvokeAsync(StateHasChanged);
        await DetachAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (isOpen)
            await DetachAsync();

        dotNetRef?.Dispose();
        GC.SuppressFinalize(this);
    }

    private async Task DetachAsync()
    {
        try
        {
            await JsRuntime.InvokeVoidAsync("astarMobileMenu.detach", triggerElement);
        }
        catch (JSException exception)
        {
            ComponentInteropLog.InvocationFailed(Logger, exception, nameof(MobileMenu), "detach menu");
        }
    }
}
