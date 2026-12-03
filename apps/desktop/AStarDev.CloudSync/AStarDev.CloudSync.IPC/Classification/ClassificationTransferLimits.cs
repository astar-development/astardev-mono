namespace AStarDev.CloudSync.IPC;

/// <summary>The sizes both sides of a classification file transfer agree on.</summary>
public static class ClassificationTransferLimits
{
    /// <summary>The most file bytes one message carries; base64 in its envelope still fits the 1 MiB frame.</summary>
    public const int PartSize = 512 * 1024;

    /// <summary>The largest file that can be imported, which bounds what the daemon holds in memory.</summary>
    public const int MaxImportSize = 64 * 1024 * 1024;

    /// <summary>How many parts a file of <paramref name="size"/> bytes travels in: at least one.</summary>
    /// <param name="size">The file size in bytes.</param>
    public static int PartsOf(long size) => (int)Math.Max(1, (size + PartSize - 1) / PartSize);
}
