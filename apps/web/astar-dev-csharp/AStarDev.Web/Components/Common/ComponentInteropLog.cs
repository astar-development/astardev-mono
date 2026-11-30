using Microsoft.Extensions.Logging;

namespace AStarDev.Web.Components.Common;

internal static partial class ComponentInteropLog
{
    [LoggerMessage(EventId = 6215, Level = LogLevel.Warning, Message = "JavaScript interop failed in {Component} during {Operation}.")]
    internal static partial void InvocationFailed(ILogger logger, Exception exception, string component, string operation);
}
