using AStarDev.Web.Theming;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace AStarDev.Web.Components.Common;

public partial class ThemeSwitcher : ComponentBase, IDisposable
{
    private static readonly IReadOnlyList<ThemeOption> options =
    [
        ThemeOptionFactory.Create(Theme.Dark, "\U0001F319", "Switch to dark theme"),
        ThemeOptionFactory.Create(Theme.Light, "☀", "Switch to light theme"),
        ThemeOptionFactory.Create(Theme.Metal, "⚡", "Switch to metal theme"),
        ThemeOptionFactory.Create(Theme.Polished, "◆", "Switch to polished theme"),
    ];

    private bool disposed;

    protected override void OnInitialized() => ThemeState.OnChange += StateHasChanged;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
            return;

        await ThemeState.InitializeAsync();
        StateHasChanged();
    }

    private async Task SelectAsync(Theme theme)
    {
        await ThemeState.SetThemeAsync(theme);

        try
        {
            await JsRuntime.InvokeVoidAsync("astarTheme.applyThemeClass", theme.ToString().ToLowerInvariant());
        }
        catch (JSException exception)
        {
            ComponentInteropLog.InvocationFailed(Logger, exception, nameof(ThemeSwitcher), "apply theme");
        }
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (disposed)
            return;

        disposed = true;

        if (disposing)
            ThemeState.OnChange -= StateHasChanged;
    }
}
