namespace AStarDev.PhotoAndFileManager.Cleanup;

/// <summary>Which rule found a screenshot.</summary>
internal enum ScreenshotRule
{
    /// <summary>The file name says so, such as <c>Screenshot_20260101-101010.png</c> or <c>Captura de pantalla 2026-01-01.png</c>.</summary>
    Name,

    /// <summary>The file is in a screenshots folder.</summary>
    Folder,

    /// <summary>A PNG with no camera details whose size is a common screen size.</summary>
    ScreenSize,

    /// <summary>The AI tagger tagged it <c>screenshot</c>.</summary>
    AiTag
}

/// <summary>Decides whether a photo is a screenshot, and by which rule: name, then folder, then screen size, then the AI tag.</summary>
internal static class ScreenshotRules
{
    /// <summary>What screenshot file names start with or contain, in the languages the apps are used in and the common phone and desktop systems.</summary>
    public static readonly IReadOnlyList<string> NamePatterns =
        ["screenshot", "screen shot", "screen_shot", "screencap", "captura de pantalla", "captura_de_pantalla", "bildschirmfoto", "capture d'écran", "capture d’écran", "schermafbeelding", "schermata"];

    /// <summary>Folder names that hold screenshots.</summary>
    public static readonly IReadOnlyList<string> FolderNames = ["screenshots", "screen shots", "screenshot", "capturas de pantalla", "capturas", "bildschirmfotos", "screencaps"];

    /// <summary>Common phone, tablet and desktop screen sizes in pixels, either way round.</summary>
    public static readonly IReadOnlySet<(int, int)> ScreenSizes = new HashSet<(int, int)>(new (int, int)[]
    {
        (1280, 720), (1280, 800), (1366, 768), (1440, 900), (1536, 864), (1600, 900), (1680, 1050), (1920, 1080), (1920, 1200), (2560, 1080), (2560, 1440), (2560, 1600),
        (2880, 1800), (3024, 1964), (3440, 1440), (3456, 2234), (3840, 2160), (2048, 1536), (2732, 2048), (2360, 1640), (2388, 1668),
        (1334, 750), (1792, 828), (1920, 1080), (2208, 1242), (2436, 1125), (2532, 1170), (2556, 1179), (2688, 1242), (2778, 1284), (2796, 1290),
        (1600, 720), (2280, 1080), (2340, 1080), (2400, 1080), (3088, 1440), (3120, 1440), (3200, 1440)
    }.SelectMany(size => new[] { size, (size.Item2, size.Item1) }));

    /// <summary>The rule that finds <paramref name="relativePath"/> a screenshot; none when it is not one.</summary>
    /// <param name="relativePath">The file's path within its account, with <c>/</c> between folders.</param>
    /// <param name="width">The image's width, when known.</param>
    /// <param name="height">The image's height, when known.</param>
    /// <param name="cameraMake">The camera maker from its EXIF, when it has one.</param>
    /// <param name="aiTagged">Whether the AI tagger tagged it <c>screenshot</c>.</param>
    public static ScreenshotRule? Match(string relativePath, int? width, int? height, string? cameraMake, bool aiTagged)
    {
        var name = Path.GetFileName(relativePath);
        if (NamePatterns.Any(pattern => name.Contains(pattern, StringComparison.OrdinalIgnoreCase))) return ScreenshotRule.Name;

        var folders = relativePath.Split('/')[..^1];
        if (folders.Any(folder => FolderNames.Contains(folder.Trim(), StringComparer.OrdinalIgnoreCase))) return ScreenshotRule.Folder;

        if (name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(cameraMake) && width is { } w && height is { } h && ScreenSizes.Contains((w, h)))
        {
            return ScreenshotRule.ScreenSize;
        }

        return aiTagged ? ScreenshotRule.AiTag : null;
    }
}
