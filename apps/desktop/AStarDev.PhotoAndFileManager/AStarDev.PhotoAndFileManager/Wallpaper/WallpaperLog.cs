using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.Wallpaper;

/// <summary>The wallpaper's log messages. The photo is never named, so its folder names do not reach the logs.</summary>
internal static partial class WallpaperLog
{
    [LoggerMessage(EventId = 120, Level = LogLevel.Information, Message = "Desktop wallpaper changed on {Desktop}")]
    public static partial void Changed(ILogger logger, WallpaperDesktop desktop);

    [LoggerMessage(EventId = 121, Level = LogLevel.Warning, Message = "The desktop wallpaper could not be changed: {Reason}")]
    public static partial void Failed(ILogger logger, string reason);

    [LoggerMessage(EventId = 122, Level = LogLevel.Warning, Message = "No photo fits a {Width} × {Height} screen; it keeps its wallpaper")]
    public static partial void NoPhotoForScreen(ILogger logger, int width, int height);
}
