namespace AStarDev.PhotoAndFileManager.Classification;

/// <summary>Says when the photo and file manager holds the terms and tags itself: once CloudSync's are copied, or were found not to exist. Nothing adds a term or a tag before that, because it could clash with the copy.</summary>
internal sealed class ClassificationReady
{
    private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Raised once, when it becomes ready, on the thread that says so.</summary>
    public event Action? Changed;

    /// <summary>Whether it is ready. Once it is, it stays so.</summary>
    public bool IsReady => ready.Task.IsCompleted;

    /// <summary>Waits until it is ready. Cancellation propagates as <see cref="OperationCanceledException"/>.</summary>
    public Task WaitAsync(CancellationToken cancellationToken) => ready.Task.WaitAsync(cancellationToken);

    /// <summary>Lets everything that waits carry on.</summary>
    public void Set()
    {
        if (ready.TrySetResult()) Changed?.Invoke();
    }
}
