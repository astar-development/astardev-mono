using AStarDev.CloudSync.Daemon.Startup;
using AStarDev.CloudSync.Errors;

namespace AStarDev.CloudSync.Daemon;

/// <summary>A file could not be moved to the desktop trash and stays in place.</summary>
/// <param name="Reason">What the trash tool reported.</param>
internal sealed record TrashFailed(string Reason) : IErrorInfo
{
    /// <inheritdoc/>
    public ErrorCode Code => DaemonErrorCodes.TrashFailed;

    /// <inheritdoc/>
    public string HelpLink => ErrorLinks.For(Code);
}
