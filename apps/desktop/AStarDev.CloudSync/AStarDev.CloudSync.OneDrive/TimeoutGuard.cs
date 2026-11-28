using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.OneDrive;

/// <summary>Tells a timeout apart from the caller cancelling, so a timed-out request can fail and retry while a cancelled one still propagates.</summary>
internal static class TimeoutGuard
{
    /// <summary>Waits for a task and treats its cancellation as a timeout unless the caller's token asked for it, as when an <see cref="HttpClient"/> timeout or a stall timer fires.</summary>
    /// <typeparam name="T">The type of the task's result.</typeparam>
    /// <param name="task">The work, already started with a token that the caller's token cancels.</param>
    /// <param name="cancellationToken">The caller's token. Its cancellation propagates as <see cref="OperationCanceledException"/>, never as a timeout.</param>
    /// <returns>The task's result, or <see cref="None{T}"/> when the task was cancelled but the caller was not. Any other exception the task throws is rethrown.</returns>
    public static async Task<Option<T>> UnlessTimedOutAsync<T>(Task<T> task, CancellationToken cancellationToken) where T : notnull
    {
        await ((Task)task).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        cancellationToken.ThrowIfCancellationRequested();

        return task.IsCanceled ? Option.None<T>() : Option.Some(await task.ConfigureAwait(false));
    }
}
