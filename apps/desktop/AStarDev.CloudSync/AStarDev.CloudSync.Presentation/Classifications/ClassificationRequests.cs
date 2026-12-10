using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Presentation.Classifications;

/// <summary>Sends one command to the daemon on its own connection.</summary>
internal static class ClassificationRequests
{
    /// <summary>Connects, sends <paramref name="command"/> and waits for the answer.</summary>
    /// <param name="createClient">Creates a fresh client; one client is one connection.</param>
    /// <param name="command">The command to send.</param>
    /// <param name="fallback">The text to show when the daemon declined without giving a reason.</param>
    /// <param name="cancellationToken">Cancelling abandons the wait and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>Success when the daemon accepted, otherwise why not, worded for the user.</returns>
    public static async Task<Result<Unit, ConnectFailure>> SendAsync(Func<IIpcClient> createClient, ICommand command, string fallback, CancellationToken cancellationToken)
    {
        await using var client = createClient();
        if (await client.ConnectAsync(cancellationToken) is Fail<Unit, IpcError> unreachable) return new Fail<Unit, ConnectFailure>(ConnectFailure.From(unreachable.Error));

        return (await client.SendAsync(command, cancellationToken).MapErrorAsync(ConnectFailure.From)).Bind(sent => sent.Outcome == CommandOutcome.Accepted ? Result.Success<Unit, ConnectFailure>(Unit.Instance) : Result.Failure<Unit, ConnectFailure>(ConnectFailure.Rejected(sent, fallback)));
    }
}
