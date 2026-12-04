using AStarDev.CloudSync.Errors;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon.Startup;

internal static class DaemonErrorCodes
{
    public static readonly ErrorCode StartupStageFailed = Of("CS-DAEMON-0001");
    public static readonly ErrorCode TrashFailed = Of("CS-DAEMON-0002");

    private static ErrorCode Of(string value) => ErrorCode.Create(value) is Ok<ErrorCode, InvalidErrorCode> ok ? ok.Value : default;
}
