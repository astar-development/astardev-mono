using AStarDev.CloudSync.Presentation.Connection;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace AStarDev.CloudSync.Web.Hosting;

/// <summary>Keeps one daemon connection per circuit: it starts when the browser tab connects and stops when the circuit closes.</summary>
/// <param name="connection">The circuit's own connection.</param>
internal sealed class ConnectionCircuitHandler(ConnectionViewModel connection) : CircuitHandler, IAsyncDisposable
{
    private readonly CancellationTokenSource stopping = new();
    private Task running = Task.CompletedTask;

    /// <inheritdoc />
    public override Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        running = connection.RunAsync(stopping.Token);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override async Task OnCircuitClosedAsync(Circuit circuit, CancellationToken cancellationToken) => await StopAsync();

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        stopping.Dispose();
    }

    private async Task StopAsync()
    {
        if (!stopping.IsCancellationRequested) await stopping.CancelAsync();

        try
        {
            await running;
        }
        catch (OperationCanceledException)
        {
            // The circuit closed: cancelling is how the connection stops.
        }
    }
}
