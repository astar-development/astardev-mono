using AStarDev.CloudSync.Presentation.Notifications;
namespace AStarDev.CloudSync.UI.Notifications;

/// <summary>The in-app notification list: keeps the newest <see cref="Capacity"/> notifications it is given, oldest first, so a view can list them. Safe to call from any thread.</summary>
internal sealed class InAppNotificationPresenter : INotificationPresenter
{
    private const int Capacity = 100;

    private readonly Lock gate = new();
    private readonly Queue<Notification> presented = new(Capacity);

    /// <summary>A copy of the notifications kept now, oldest first.</summary>
    public IReadOnlyList<Notification> Presented
    {
        get
        {
            lock (gate) return [.. presented];
        }
    }

    /// <inheritdoc/>
    public void Present(Notification notification)
    {
        lock (gate)
        {
            if (presented.Count == Capacity) presented.Dequeue();
            presented.Enqueue(notification);
        }
    }
}
