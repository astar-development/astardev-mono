namespace AStarDev.CloudSync.Web.Hosting;

/// <summary>
/// Runs presentation work on one circuit's renderer, as the Avalonia UI runs it on its UI thread.
/// Daemon events arrive on the IPC read loop; the root layout attaches its <c>InvokeAsync</c> when it first renders, and work posted before that waits in order.
/// </summary>
internal sealed class CircuitDispatcher
{
    private readonly Lock gate = new();
    private readonly Queue<Action> waiting = new();
    private Func<Action, Task>? invoke;

    /// <summary>Runs <paramref name="action"/> on the circuit's renderer, or queues it until <see cref="Attach"/>.</summary>
    /// <param name="action">The work to run.</param>
    public void Post(Action action)
    {
        Func<Action, Task>? attached;
        lock (gate)
        {
            attached = invoke;
            if (attached is null)
            {
                waiting.Enqueue(action);

                return;
            }
        }

        _ = attached(action);
    }

    /// <summary>Starts running posted work through <paramref name="invokeAsync"/>, beginning with the work that waited. Later calls replace the target.</summary>
    /// <param name="invokeAsync">A component's <c>InvokeAsync</c>.</param>
    public void Attach(Func<Action, Task> invokeAsync)
    {
        List<Action> queued;
        lock (gate)
        {
            invoke = invokeAsync;
            queued = [.. waiting];
            waiting.Clear();
        }

        foreach (var action in queued) _ = invokeAsync(action);
    }
}
